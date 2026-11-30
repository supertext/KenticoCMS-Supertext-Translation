#!/bin/sh
# Starts the Xperience demo: installs the database on the first start (Kentico's dbmanager with the
# Dancing Goat sample data), then runs the site. The demo itself (license key, languages, accounts)
# is prepared by SupertextDemo/DemoSetupModule.cs when the application starts.
#
# Variables (Railway): SQL_SERVER (default server.railway.internal), SQL_SA_PASSWORD, SQL_DATABASE
# (default xperience), KENTICO_LICENSE_KEY, DEMO_ADMIN_* / DEMO_EDITOR_*, SUPERTEXT_API_KEY,
# PORT (Railway sets it), DEMO_SITE_DOMAIN (default RAILWAY_PUBLIC_DOMAIN), DEMO_RECREATE_DATABASE=1
# to start over. Passwords and keys are never printed.
set -eu

SQL_SERVER="${SQL_SERVER:-server.railway.internal}"
SQL_DATABASE="${SQL_DATABASE:-xperience}"
PORT="${PORT:-8080}"
DOMAIN="${DEMO_SITE_DOMAIN:-${RAILWAY_PUBLIC_DOMAIN:-localhost}}"

if [ -z "${SQL_SA_PASSWORD:-}" ]; then
    echo "supertext-demo: SQL_SA_PASSWORD is not set." >&2
    exit 1
fi

# A stable salt for Xperience's macro signatures, derived from the database password, so it is the
# same on every start without being stored anywhere.
SALT="$(printf 'supertext-demo:%s' "$SQL_SA_PASSWORD" | sha256sum | cut -c1-32)"
export CMSHashStringSalt="${CMS_HASH_STRING_SALT:-$SALT}"
export ConnectionStrings__CMSConnectionString="Data Source=${SQL_SERVER};Initial Catalog=${SQL_DATABASE};Integrated Security=False;Persist Security Info=False;User ID=sa;Password=${SQL_SA_PASSWORD};Connect Timeout=60;Encrypt=False;Current Language=English;"

cd /demo/DancingGoat
LICENSE_ARGS=""
if [ -n "${KENTICO_LICENSE_KEY:-}" ]; then
    printf '%s' "$KENTICO_LICENSE_KEY" > /tmp/license.txt
    LICENSE_ARGS="--license-file /tmp/license.txt"
fi
RECREATE=""
if [ "${DEMO_RECREATE_DATABASE:-}" = "1" ]; then
    RECREATE="--recreate-existing-database"
    echo "supertext-demo: DEMO_RECREATE_DATABASE=1, the database is installed again."
fi
# The built-in 'administrator' account gets a random password; the demo signs in with DEMO_ADMIN_*.
ADMIN_PASSWORD="$(head -c 24 /dev/urandom | base64 | tr -d '/+=')Aa1!"

attempt=0
while :; do
    attempt=$((attempt + 1))
    # shellcheck disable=SC2086
    output="$(dotnet kentico-xperience-dbmanager -- -s "$SQL_SERVER" -d "$SQL_DATABASE" -u sa -p "$SQL_SA_PASSWORD" \
        -a "$ADMIN_PASSWORD" --hash-string-salt "$CMSHashStringSalt" --sample-website-domain "$DOMAIN" \
        --connection-timeout 15 $LICENSE_ARGS $RECREATE 2>&1 || true)"
    case "$output" in
        *"is ready to be used"*)
            echo "supertext-demo: database '$SQL_DATABASE' installed with the Dancing Goat sample site."
            break ;;
        *"already exists"*)
            echo "supertext-demo: database '$SQL_DATABASE' already installed."
            break ;;
    esac
    if [ "$attempt" -ge 20 ]; then
        echo "supertext-demo: the database couldn't be installed. Last output:" >&2
        printf '%s\n' "$output" | grep -v -i "password" >&2
        exit 1
    fi
    echo "supertext-demo: SQL Server at $SQL_SERVER not ready yet (attempt $attempt), retrying in 10 s: $(printf '%s\n' "$output" | grep -v -i password | grep -v -i workload | tail -n 1)"
    sleep 10
done
rm -f /tmp/license.txt
# dbmanager writes the connection string (with the password) into appsettings.json; the app reads
# it from the environment instead, so remove it from the file again.
sed -i 's/"CMSConnectionString": *"[^"]*"/"CMSConnectionString": ""/' appsettings.json /app/appsettings.json 2>/dev/null || true

export ASPNETCORE_URLS="http://0.0.0.0:${PORT}"
cd /app
exec dotnet DancingGoat.dll
