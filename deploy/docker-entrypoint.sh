#!/bin/sh
set -eu
umask 077

# Tokens stay in the process environment, never in the bundled configuration.
: "${Lagrange__Protocol__Signer__Token:?Set Lagrange__Protocol__Signer__Token to the Tong.sign access token}"
: "${Milky__AccessToken:?Set Milky__AccessToken for the Milky API}"

if [ ! -f /data/appsettings.json ]; then
    cp /opt/lagrange/appsettings.default.json /data/appsettings.json
fi

# Tong.sign has no persisted SDK/token owner to restore after a process exits.
# Preserve all previous tickets while starting an explicit, fresh login instance.
mkdir -p /data/sessions
run_dir=$(mktemp -d /data/sessions/login.XXXXXXXXXX)
cp /data/appsettings.json "$run_dir/appsettings.json"
cd "$run_dir"
printf 'Starting a fresh login instance in %s; previous sessions are retained.\n' "$run_dir"
exec dotnet /opt/lagrange/Lagrange.Milky.dll --no-stdin "$@"
