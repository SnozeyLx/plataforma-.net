# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Restore from the project files only, so code changes reuse the restored layer.
COPY Directory.Build.props ./
COPY src/Plataforma.Core/Plataforma.Core.csproj src/Plataforma.Core/
COPY src/Plataforma.Database/Plataforma.Database.csproj src/Plataforma.Database/
COPY src/Plataforma.ApiDocs/Plataforma.ApiDocs.csproj src/Plataforma.ApiDocs/
COPY src/Plataforma.AuthApi/Plataforma.AuthApi.csproj src/Plataforma.AuthApi/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet restore src/Plataforma.AuthApi/Plataforma.AuthApi.csproj

COPY src/Plataforma.Core/ src/Plataforma.Core/
COPY src/Plataforma.Database/ src/Plataforma.Database/
COPY src/Plataforma.ApiDocs/ src/Plataforma.ApiDocs/
COPY src/Plataforma.AuthApi/ src/Plataforma.AuthApi/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet publish src/Plataforma.AuthApi/Plataforma.AuthApi.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER app
# The runtime image has no curl/wget: probe /health over bash's /dev/tcp.
HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 \
    CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080 && printf "GET /health HTTP/1.0\r\nHost: localhost\r\n\r\n" >&3 && head -n1 <&3 | grep -q " 200 "'
ENTRYPOINT ["dotnet", "Plataforma.AuthApi.dll"]
