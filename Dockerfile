# syntax=docker/dockerfile:1

# 1. CSS/JS (Tailwind scans the Razor views, so they are part of the input)
FROM node:24-bookworm-slim AS assets
WORKDIR /repo
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/FootballBooking.Web/ src/FootballBooking.Web/
RUN npm run build

# 2. .NET publish
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY NuGet.Config ./
COPY src/FootballBooking.Domain/*.csproj src/FootballBooking.Domain/
COPY src/FootballBooking.Application/*.csproj src/FootballBooking.Application/
COPY src/FootballBooking.Infrastructure/*.csproj src/FootballBooking.Infrastructure/
COPY src/FootballBooking.Web/*.csproj src/FootballBooking.Web/
RUN dotnet restore src/FootballBooking.Web/FootballBooking.Web.csproj
COPY src/ src/
COPY --from=assets /repo/src/FootballBooking.Web/wwwroot/css/ src/FootballBooking.Web/wwwroot/css/
COPY --from=assets /repo/src/FootballBooking.Web/wwwroot/js/ src/FootballBooking.Web/wwwroot/js/
RUN dotnet publish src/FootballBooking.Web/FootballBooking.Web.csproj -c Release --no-restore -o /app /p:UseAppHost=false

# 3. Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app ./
USER $APP_UID
# Render overrides PORT; the app binds 0.0.0.0:$PORT.
ENV PORT=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "FootballBooking.Web.dll"]
