#!/bin/sh
set -eu
umask 077

# Tokens stay in the process environment, never in the bundled configuration.
: "${Lagrange__Protocol__Signer__Token:?Set Lagrange__Protocol__Signer__Token to the Tong.sign access token}"
: "${Milky__AccessToken:?Set Milky__AccessToken for the Milky API}"

if [ ! -f /data/appsettings.json ]; then
    cp /opt/lagrange/appsettings.default.json /data/appsettings.json
fi

# Reuse QQ tickets locally; the provider always creates fresh remote signing state.
# Explicit fresh mode archives tickets, rather than deleting or rewriting them.
mode=${LAGRANGE_LOGIN_MODE:-resume}
run_dir=/data/session
case "$mode" in
    resume) ;;
    fresh)
        if [ -d "$run_dir" ]; then
            mkdir -p /data/sessions
            archive=$(mktemp -d /data/sessions/previous.XXXXXXXXXX)
            mv "$run_dir" "$archive/session"
            printf 'Archived the previous login directory in %s/session.\n' "$archive"
        fi
        ;;
    *) printf 'LAGRANGE_LOGIN_MODE must be resume or fresh.\n' >&2; exit 64 ;;
esac
mkdir -p "$run_dir"
cp /data/appsettings.json "$run_dir/appsettings.json"
cd "$run_dir"
printf 'Starting login in %s (mode=%s); signing state is reinitialized.\n' "$run_dir" "$mode"
exec dotnet /opt/lagrange/Lagrange.Milky.dll --no-stdin "$@"
