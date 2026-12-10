FROM node:22-bookworm-slim AS web
WORKDIR /src
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY tsconfig.json vite.config.ts index.html hmis-demo.html ./
COPY web ./web
COPY extension/result-fill.mjs extension/fill-draft.mjs ./extension/
RUN npm run build && npm prune --omit=dev --no-audit --no-fund

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY server/ReportRelay.csproj server/packages.lock.json ./server/
RUN dotnet restore server --locked-mode
COPY server ./server
COPY fixtures ./fixtures
COPY --from=web /src/server/wwwroot ./server/wwwroot
RUN dotnet publish server --no-restore -c Release -o /output

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=web /usr/local/bin/node /usr/local/bin/node
COPY --from=web /src/node_modules ./node_modules
COPY --from=build /output ./
COPY tools/recognize.mjs ./tools/recognize.mjs
RUN mkdir /data && chown "$APP_UID" /data
ENV ASPNETCORE_HTTP_PORTS=8080 Relay__DataPath=/data Relay__OcrPath=/app/tools/recognize.mjs
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "ReportRelay.dll"]
