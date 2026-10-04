import { useEffect } from 'react'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useQueryClient } from '@tanstack/react-query'

interface TicketChangedEvent {
  ticketId: string
  changeType: string
}

export function useTicketRealtime(ticketId?: string) {
  const queryClient = useQueryClient()

  useEffect(() => {
    let disposed = false
    let retryTimer: ReturnType<typeof setTimeout> | undefined
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/tickets', { accessTokenFactory: () => localStorage.getItem('sd_token') ?? '' })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build()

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
    connection.onreconnected(async () => {
      if (disposed) return
      refresh()
      if (ticketId) {
        try { await connection.invoke('JoinTicket', ticketId) } catch { /* refresh still keeps the current view usable */ }
      }
    })

    const start = async () => {
      if (disposed) return
      try {
        await connection.start()
      } catch {
        if (!disposed) retryTimer = setTimeout(() => { void start() }, 5000)
        return
      }
      if (ticketId) {
        try { await connection.invoke('JoinTicket', ticketId) } catch { /* Ticket queries remain the source of truth. */ }
      }
    }
    void start()

    return () => {
      disposed = true
      if (retryTimer) clearTimeout(retryTimer)
      connection.off('TicketChanged')
      void connection.stop()
    }
  }, [queryClient, ticketId])
}
