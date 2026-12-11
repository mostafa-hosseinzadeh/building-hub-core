# BuildingHub Core image (ADR 0007). The official .NET 10 images are Ubuntu 24.04 (glibc), which the SkiaSharp and
# HarfBuzzSharp native libraries need (ADR 0008); tags are pinned to the distribution so it never changes silently.
# Build arguments:
#   REGISTRY      base image registry or mirror (default mcr.microsoft.com)
#   NUGET_SOURCE  optional NuGet mirror used instead of nuget.org
#   VERSION       release version shown on the About page
ARG REGISTRY=mcr.microsoft.com

FROM ${REGISTRY}/dotnet/sdk:10.0-noble AS build
ARG NUGET_SOURCE=
ARG VERSION=0.0.0-dev
# Set by BuildKit (amd64 or arm64); publishing for one runtime keeps only that platform's native libraries.
ARG TARGETARCH
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig BuildingHub.slnx ./
COPY src/ src/
RUN if [ -n "$NUGET_SOURCE" ]; then \
      dotnet nuget disable source nuget.org && dotnet nuget add source "$NUGET_SOURCE" --name mirror; \
    fi \
 && case "${TARGETARCH:-amd64}" in amd64) rid=linux-x64 ;; arm64) rid=linux-arm64 ;; *) echo "unsupported architecture $TARGETARCH"; exit 1 ;; esac \
 && dotnet publish src/BuildingHub.Api/BuildingHub.Api.csproj -c Release -o /app -r "$rid" --self-contained false \
      -p:Version="$VERSION" -p:InformationalVersion="$VERSION"

FROM ${REGISTRY}/dotnet/aspnet:10.0-noble AS runtime
WORKDIR /app
COPY --from=build /app ./
COPY LICENSE NOTICE THIRD-PARTY-NOTICES.md ./
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0
RUN mkdir -p /data/files /data/logs && chown -R "$APP_UID" /data
USER $APP_UID
EXPOSE 8080
VOLUME ["/data/files", "/data/logs"]
ENTRYPOINT ["dotnet", "BuildingHub.Api.dll"]
