# Demo of Supertext Translation for Xperience by Kentico: Kentico's Dancing Goat sample site
# (generated from Kentico's own template at build time, so no Kentico code is copied into this
# repository) with the package from src/ as a project reference, and a small overlay that
# prepares the demo on start (license key, languages, demo accounts). See docs/DEVELOPER.md → Demo.
#
# Built from the repository root: docker build -f demo/Dockerfile .
# The SDK image is also the runtime image: Kentico's database installer (dbmanager) is a
# .NET tool that runs against the project on the first start. The template's post-actions (exit code
# 104 with scripts off) aren't needed: the build restores and publishes itself.
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS app

ARG KENTICO_VERSION=31.11.0
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    NUGET_PACKAGES=/nuget

WORKDIR /src
COPY global.json ./
COPY lib/ lib/
COPY src/ src/
COPY README.md ./

WORKDIR /demo
RUN dotnet new install "Kentico.Xperience.Templates@${KENTICO_VERSION}" \
 && (dotnet new kentico-xperience-sample-mvc -n DancingGoat -o DancingGoat --allow-scripts No --no-restore || true) \
 && test -f DancingGoat/DancingGoat.csproj \
 && rm -rf DancingGoat/.claude DancingGoat/.github DancingGoat/.mcp.json
COPY demo/overlay/ DancingGoat/
WORKDIR /demo/DancingGoat
RUN dotnet add DancingGoat.csproj reference /src/src/Supertext.Kentico.Xperience.Translation/Supertext.Kentico.Xperience.Translation.csproj \
 && dotnet tool restore \
 && dotnet publish DancingGoat.csproj -c Release -o /app \
 && rm -rf obj bin \
 && find /nuget -mindepth 1 -maxdepth 1 ! -name kentico.xperience.dbmanager -exec rm -rf {} +

COPY demo/entrypoint.sh /usr/local/bin/supertext-demo-entrypoint
RUN chmod +x /usr/local/bin/supertext-demo-entrypoint \
 && useradd --create-home --uid 10001 demo \
 && mkdir -p /home/demo/.dotnet \
 && cp -r /root/.dotnet/toolResolverCache /home/demo/.dotnet/ \
 && chown -R demo /demo /app /nuget /home/demo
USER demo
ENV HOME=/home/demo
EXPOSE 8080
ENTRYPOINT ["supertext-demo-entrypoint"]
