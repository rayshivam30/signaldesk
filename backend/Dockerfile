FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY backend/ ./backend/
RUN dotnet restore backend/SignalDesk.Api/SignalDesk.Api.csproj
RUN dotnet publish backend/SignalDesk.Api/SignalDesk.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./
ENTRYPOINT ["dotnet", "SignalDesk.Api.dll"]
