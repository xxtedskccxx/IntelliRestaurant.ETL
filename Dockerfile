# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY IntelliRestaurant.ETL.csproj ./
RUN dotnet restore

COPY . ./
RUN dotnet publish IntelliRestaurant.ETL.csproj -c Release -o /app/publish --no-restore

# Stage 2: Runtime (non-root)
FROM mcr.microsoft.com/dotnet/runtime:9.0 AS runtime
WORKDIR /app

RUN useradd -m appuser
COPY --from=build /app/publish ./
RUN mkdir -p /app/staging /app/logs /app/data && chown -R appuser:appuser /app

USER appuser
ENTRYPOINT ["dotnet", "IntelliRestaurant.ETL.dll"]
