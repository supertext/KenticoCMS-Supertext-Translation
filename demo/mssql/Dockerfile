# SQL Server for the Kentico demo on Railway (service "MS SQL Server" in supertext-cms-demos):
# Microsoft's image plus an entrypoint that makes it run on a Railway volume (owner, 16 KB sectors,
# small crash dumps). Built from the repository root: docker build -f demo/mssql/Dockerfile .
# Adapted from github.com/two-workspaces/mssql (MIT). See docs/DEVELOPER.md → Demo.
FROM mcr.microsoft.com/mssql/server:2022-latest@sha256:4525e3efac9f3e241cb003bb2ff2a82818b502f37e12049d788b1a9fa7e13b7f
# The entrypoint must start as root to give the Railway volume (mounted as root) to the mssql user; it then
# runs SQL Server as mssql (setpriv), so nothing keeps running as root.
# nosemgrep: dockerfile.security.last-user-is-root.last-user-is-root
USER root
COPY demo/mssql/railway-entrypoint.sh /usr/local/bin/railway-entrypoint.sh
RUN chmod 755 /usr/local/bin/railway-entrypoint.sh
ENV MSSQL_PID=Express
ENTRYPOINT ["/usr/local/bin/railway-entrypoint.sh"]
