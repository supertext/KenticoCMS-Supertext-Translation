#!/bin/bash
# Starts SQL Server on a Railway volume: starts as root, gives the volume to the mssql user, turns on
# trace flag 1800 (Railway volumes report 16 KB sectors; without it SQL Server logs "misaligned log
# IOs" while opening master and dies with a stack overflow), keeps crash dumps small (a full dump is
# about 1 GB and fills the volume within a few restarts), then runs SQL Server as mssql.
# Adapted from github.com/two-workspaces/mssql (MIT License, Copyright (c) 2026 Nomideusz).
set -euo pipefail

data=/var/opt/mssql
mkdir -p "$data"
if [ "$(stat -c %u "$data")" != "$(id -u mssql)" ]; then
  echo "[supertext-sql] giving $data to the mssql user"
  chown -R mssql:"$(id -g mssql)" "$data"
fi

/opt/mssql/bin/mssql-conf traceflag 1800 on >/dev/null
/opt/mssql/bin/mssql-conf set coredump.coredumptype mini >/dev/null
chown mssql:"$(id -g mssql)" "$data/mssql.conf" 2>/dev/null || true
rm -rf "$data"/log/core.sqlservr.*

export HOME=$data
setpriv --reuid="$(id -u mssql)" --regid="$(id -g mssql)" --init-groups \
  /opt/mssql/bin/launch_sqlservr.sh /opt/mssql/bin/sqlservr &
server=$!
# The stock launcher doesn't pass signals on: stop SQL Server on a redeploy so it shuts down cleanly.
trap 'pkill -TERM -x sqlservr 2>/dev/null || true' TERM INT
rc=0
wait "$server" || rc=$?
wait "$server" 2>/dev/null || true
if [ -f "$data/log/errorlog" ]; then
  echo "[supertext-sql] SQL Server exited ($rc). The end of its errorlog:"
  tr -d '\000\r' <"$data/log/errorlog" | tail -25 | sed 's/^/[errorlog] /'
fi
exit "$rc"
