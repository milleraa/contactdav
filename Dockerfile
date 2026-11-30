# --- frontend: React + MUI ---
FROM node:22-alpine AS frontend
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci --no-fund --no-audit
COPY web/ ./
RUN npm run build

# --- backend: .NET 10 ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY src/ContactDav.Server ./src/ContactDav.Server
RUN dotnet publish src/ContactDav.Server -c Release -o /app /p:UseAppHost=false

# --- runtime ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=backend /app ./
COPY --from=frontend /src/web/dist ./wwwroot
ENV ASPNETCORE_URLS=http://+:8080
VOLUME ["/app/data"]
EXPOSE 8080
ENTRYPOINT ["dotnet", "ContactDav.Server.dll"]
