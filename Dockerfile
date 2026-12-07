# 1) Frontend Angular
FROM node:22-alpine AS web
WORKDIR /web
COPY web/package*.json ./
RUN npm ci
COPY web/ ./
RUN npx ng build --output-path=/out

# 2) Backend .NET 10 (Clean Architecture)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY global.json VortexHubMoradia.slnx ./
COPY src/ src/
RUN dotnet publish src/HubMoradia.Api/HubMoradia.Api.csproj -c Release -o /app
COPY --from=web /out/browser /app/wwwroot

# 3) Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
RUN mkdir -p /data/files && chown -R app:app /data
USER app
ENTRYPOINT ["dotnet", "HubMoradia.Api.dll"]
