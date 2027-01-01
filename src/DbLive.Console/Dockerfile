# The image ghcr.io/zacoders/dblive: "The Docker image" in Development.md.
# The build context is a folder with the published tool for each platform, amd64/ and arm64/. Nothing runs in the build, so
# one machine builds both platforms without emulation.

# The small image that has ICU: without ICU Microsoft.Data.SqlClient does not open a connection.
FROM mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled-extra

LABEL org.opencontainers.image.title="DbLive" \
      org.opencontainers.image.description="Deploys and tests a SQL Server or PostgreSQL database from a folder of SQL scripts" \
      org.opencontainers.image.source="https://github.com/zacoders/DbLive" \
      org.opencontainers.image.documentation="https://zacoders.github.io/DbLive/docker/" \
      org.opencontainers.image.licenses="MIT"

ARG TARGETARCH
COPY ${TARGETARCH}/ /app/

# the user of the base image without root permissions.
USER $APP_UID

ENTRYPOINT ["dotnet", "/app/DbLive.Console.dll"]
