# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Restore from the project files only, so code changes reuse the restored layer.
COPY Directory.Build.props ./
COPY src/Plataforma.Core/Plataforma.Core.csproj src/Plataforma.Core/
COPY src/Plataforma.ApiDocs/Plataforma.ApiDocs.csproj src/Plataforma.ApiDocs/
COPY src/Games.MassiveServer/Games.MassiveServer.csproj src/Games.MassiveServer/
COPY src/Games.CoopServer/Games.CoopServer.csproj src/Games.CoopServer/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked     dotnet restore src/Games.CoopServer/Games.CoopServer.csproj

COPY src/Plataforma.Core/ src/Plataforma.Core/
COPY src/Plataforma.ApiDocs/ src/Plataforma.ApiDocs/
COPY src/Games.MassiveServer/ src/Games.MassiveServer/
COPY src/Games.CoopServer/ src/Games.CoopServer/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked     dotnet publish src/Games.CoopServer/Games.CoopServer.csproj     --configuration Release     --no-restore     --output /app/publish     /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
EXPOSE 9051/udp
COPY --from=build /app/publish .
USER app
ENTRYPOINT ["dotnet", "Games.CoopServer.dll"]
