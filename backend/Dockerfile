FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY backend/SignalDesk.Api/*.csproj backend/SignalDesk.Api/
COPY backend/SignalDesk.Application/*.csproj backend/SignalDesk.Application/
COPY backend/SignalDesk.Domain/*.csproj backend/SignalDesk.Domain/
COPY backend/SignalDesk.Infrastructure/*.csproj backend/SignalDesk.Infrastructure/
RUN dotnet restore backend/SignalDesk.Api/SignalDesk.Api.csproj
COPY backend/ ./backend/
RUN dotnet publish backend/SignalDesk.Api/SignalDesk.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
RUN mkdir -p /app/data/attachments /app/data/protection-keys && chown -R $APP_UID:$APP_UID /app/data
USER $APP_UID
COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./
ENTRYPOINT ["dotnet", "SignalDesk.Api.dll"]
