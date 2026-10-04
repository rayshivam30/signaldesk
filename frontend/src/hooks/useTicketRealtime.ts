import { useCallback, useEffect, useRef, useState } from 'react'
import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from '@microsoft/signalr'
import { useQueryClient } from '@tanstack/react-query'
import { useAuthStore } from '@/stores/authStore'

export type RealtimeConnectionState = 'connected' | 'reconnecting' | 'disconnected'

interface TicketChangedEvent {
  ticketId: string
  changeType: string
}

interface TypingChangedEvent {
  ticketId: string
  userId: string
  displayName: string
  isTyping: boolean
}

export function useTicketRealtime(ticketId?: string) {
  const queryClient = useQueryClient()
  const userId = useAuthStore(state => state.user?.id)
  const [connectionState, setConnectionState] = useState<RealtimeConnectionState>('disconnected')
  const [typingAgent, setTypingAgent] = useState<string | null>(null)
  const [onlineUserIds, setOnlineUserIds] = useState<string[]>([])
  const connectionRef = useRef<HubConnection | null>(null)
  const typingSendTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined)
  const typingReceiveTimer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined)
  // Prevent state updates after unmount
  const mountedRef = useRef(true)

  useEffect(() => {
    mountedRef.current = true
    let disposed = false
    let retryTimer: ReturnType<typeof setTimeout> | undefined

    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/tickets', { withCredentials: true })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build()
    connectionRef.current = connection

    const refresh = (event?: TicketChangedEvent) => {
      void queryClient.invalidateQueries({ queryKey: ['tickets'] })
      if (!event || event.changeType.startsWith('SLA')) {
        void queryClient.invalidateQueries({ queryKey: ['notifications'] })
      }
      if (!ticketId || !event || event.ticketId === ticketId) {
        if (ticketId) {
          void queryClient.invalidateQueries({ queryKey: ['ticket', ticketId] })
          void queryClient.invalidateQueries({ queryKey: ['ticket-messages', ticketId] })
        }
      }
    }

    connection.on('TicketChanged', (event: TicketChangedEvent) => refresh(event))
    connection.on('TypingChanged', (event: TypingChangedEvent) => {
      if (event.ticketId !== ticketId || event.userId === userId) return
      if (typingReceiveTimer.current) clearTimeout(typingReceiveTimer.current)
      setTypingAgent(event.isTyping ? event.displayName : null)
      if (event.isTyping) typingReceiveTimer.current = setTimeout(() => setTypingAgent(null), 5000)
    })
    connection.on('PresenceSnapshot', (users: string[]) => setOnlineUserIds(users))
    connection.on('PresenceChanged', (event: { userId: string; isOnline: boolean }) => {
      setOnlineUserIds(current => event.isOnline
        ? current.includes(event.userId) ? current : [...current, event.userId]
        : current.filter(user => user !== event.userId))
    })

    connection.onreconnecting(() => {
      if (!disposed && mountedRef.current) setConnectionState('reconnecting')
    })

    connection.onreconnected(async () => {
      if (disposed) return
      if (mountedRef.current) setConnectionState('connected')
      refresh()
      if (ticketId) {
        try { await connection.invoke('JoinTicket', ticketId) } catch { /* refresh still keeps the current view usable */ }
      }
    })

    connection.onclose(() => {
      if (!disposed && mountedRef.current) setConnectionState('disconnected')
      if (!disposed) retryTimer = setTimeout(() => { void start() }, 5000)
    })

    const start = async () => {
      if (disposed) return
      try {
        await connection.start()
        if (mountedRef.current) setConnectionState('connected')
      } catch {
        if (!disposed) {
          if (mountedRef.current) setConnectionState('disconnected')
          retryTimer = setTimeout(() => { void start() }, 5000)
        }
        return
      }
      if (ticketId) {
        try { await connection.invoke('JoinTicket', ticketId) } catch { /* Ticket queries remain the source of truth. */ }
      }
    }
    void start()

    return () => {
      mountedRef.current = false
      disposed = true
      if (retryTimer) clearTimeout(retryTimer)
      connection.off('TicketChanged')
      connection.off('TypingChanged')
      connection.off('PresenceSnapshot')
      connection.off('PresenceChanged')
      if (typingSendTimer.current) clearTimeout(typingSendTimer.current)
      if (typingReceiveTimer.current) clearTimeout(typingReceiveTimer.current)
      connectionRef.current = null
      void connection.stop()
    }
  }, [queryClient, ticketId, userId])

  const setTyping = useCallback((isTyping: boolean) => {
    if (typingSendTimer.current) clearTimeout(typingSendTimer.current)
    const publish = () => {
      const connection = connectionRef.current
      if (connection?.state === HubConnectionState.Connected && ticketId)
        void connection.invoke('SetTyping', ticketId, isTyping).catch(() => undefined)
    }
    publish()
    if (isTyping) typingSendTimer.current = setTimeout(() => {
      const connection = connectionRef.current
      if (connection?.state === HubConnectionState.Connected && ticketId)
        void connection.invoke('SetTyping', ticketId, false).catch(() => undefined)
    }, 1800)
  }, [ticketId])

  return { connectionState, typingAgent, setTyping, onlineAgentCount: onlineUserIds.filter(id => id !== userId).length }
}
