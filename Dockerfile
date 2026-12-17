FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish Demo.UI/Demo.UI.csproj -c Release -o /app/publish

FROM node:24-alpine
RUN npm install --global http-server@14.1.1
WORKDIR /app
COPY --from=build /app/publish/wwwroot ./wwwroot
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=5s --start-period=5s --retries=3 \
  CMD ["node", "-e", "fetch('http://127.0.0.1:8080/index.html').then(response => process.exit(response.ok ? 0 : 1)).catch(() => process.exit(1))"]
CMD ["http-server", "wwwroot", "-a", "0.0.0.0", "-p", "8080", "--gzip", "--brotli", "-c-1"]
