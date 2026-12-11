# syntax=docker/dockerfile:1.7

# Empty by default; override with: --build-context feed=../_feed
FROM scratch AS feed

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV NUGET_PACKAGES=/src/.nuget
COPY Directory.Build.props ./
COPY docker/nuget.docker.config /nuget.config
COPY src/ModHub.Web/ModHub.Web.csproj src/ModHub.Web/
RUN --mount=type=bind,from=feed,target=/feed \
    --mount=type=secret,id=github_token \
    set -e; \
    if [ -s /run/secrets/github_token ]; then \
      export NUGET_USER=x NUGET_TOKEN="$(cat /run/secrets/github_token)"; flags=""; \
    else \
      flags="--ignore-failed-sources"; \
    fi; \
    dotnet restore src/ModHub.Web/ModHub.Web.csproj --configfile /nuget.config $flags
COPY src/ModHub.Web src/ModHub.Web
RUN dotnet publish src/ModHub.Web/ModHub.Web.csproj -c Release -o /app --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN mkdir -p /data && chown app:app /data
COPY --from=build --chown=app:app /app ./
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    Site__DataDirectory=/data
USER app
EXPOSE 8080
VOLUME /data
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --retries=3 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /healthz HTTP/1.0\\r\\nHost: localhost\\r\\n\\r\\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]
ENTRYPOINT ["dotnet", "ModHub.Web.dll"]
