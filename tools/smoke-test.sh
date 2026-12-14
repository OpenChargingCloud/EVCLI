#!/bin/bash
#
# Smoke test: start the compiled vehicle in a temporary directory and check that
# the embedded web interface answers on /, the JSON API refuses unauthenticated
# requests with 401 on /api/v1/status and /api/v1/clock, and the SSH server
# greets with an SSH-2.0 banner.
#
# Used by both .github/workflows/ci.yml and .github/workflows/nightly.yml.

set -eu

dll="${1:-EVCLI/bin/Release/net11.0/cloud.charging.open.EV.dll}"
http_port="${EVCLI_SMOKE_HTTP_PORT:-18123}"
ssh_port="${EVCLI_SMOKE_SSH_PORT:-22123}"

tmp="$(mktemp -d)"
pid=""
cleanup() {
    if [ -n "$pid" ]; then
        kill "$pid" 2>/dev/null || true
        wait "$pid" 2>/dev/null || true
    fi
    rm -rf "$tmp"
}
trap cleanup EXIT

# Everything the vehicle writes - accounts, configuration, certificate store and
# log files - goes into the temporary directory, leaving the workspace clean.
dotnet "$dll" \
    --port          "$http_port" \
    --ssh-port      "$ssh_port" \
    --accounts      "$tmp/accounts" \
    --config        "$tmp/configuration.json" \
    --certificates  "$tmp/certificates" \
    --log-file      "$tmp/logs" \
    > "$tmp/console.log" 2>&1 &
pid=$!

# Two things have to be true of these curl calls, and getting one of them wrong
# cost a run each:
#
# They must not add a value of their own on failure: curl -w writes "000" itself
# when it could not connect, and a "|| echo 000" behind it made the answer
# "000000", which ended the loop on its first pass without waiting (run 35763572789).
#
# And they must not fail the step under set -e: "|| true" swallows curl's exit 7
# after curl has already written "000" to stdout (run 35764217384).
root=000
for _ in $(seq 1 60); do
    root="$(curl -sS -o "$tmp/index.html" -w '%{http_code}' "http://127.0.0.1:${http_port}/" 2>/dev/null || true)"
    root="${root:-000}"
    if [ "$root" != 000 ]; then
        break
    fi
    # Gone rather than slow: stop waiting for it.
    kill -0 "$pid" 2>/dev/null || break
    sleep 1
done

api="$(curl -sS -o /dev/null -w '%{http_code}' "http://127.0.0.1:${http_port}/api/v1/status" 2>/dev/null || true)"
api="${api:-000}"

clock="$(curl -sS -o /dev/null -w '%{http_code}' "http://127.0.0.1:${http_port}/api/v1/clock" 2>/dev/null || true)"
clock="${clock:-000}"

# A port below Linux's ephemeral range (32768-60999), below Windows' 49152, and
# clear of the default ports 22347-22353. What answers there must be an SSH server.
ssh_banner="$(timeout 5 bash -c "exec 3<>/dev/tcp/127.0.0.1/${ssh_port} && head -n 1 <&3" 2>/dev/null | tr -d '\r' || true)"

# Whether it was still there to be asked, noted before it is stopped.
running=no
kill -0 "$pid" 2>/dev/null && running=yes

kill "$pid" 2>/dev/null || true
wait "$pid" 2>/dev/null || true
pid=""

echo "GET /                -> $root"
echo "GET /api/v1/status   -> $api"
echo "GET /api/v1/clock    -> $clock"
echo "SSH ${ssh_port}            -> ${ssh_banner:-nothing}"

# What the banner says this was built from - in every run, not only a red one,
# because a stamp that reads "unknown" or "-dirty" is worth seeing while
# everything else is green.
awk '/^  built from/ { f = 1 } f && !/^  built from/ && !/^                 / { f = 0 } f' "$tmp/console.log" || true

fault=0
if [ "$root" != 200 ]; then
    echo "The web interface did not answer."
    fault=1
elif ! grep -q "Electric Vehicle" "$tmp/index.html"; then
    echo "Something answered, but it is not the embedded web interface."
    fault=1
fi
if [ "$api" != 401 ]; then
    echo "The JSON API answered $api where 401 was expected: it is supposed to be shut to anyone not signed in."
    fault=1
fi
if [ "$clock" != 401 ]; then
    echo "The clock answered $clock where 401 was expected: a 404 means the route has gone missing, a 200 that it is open to anyone."
    fault=1
fi
case "$ssh_banner" in
    SSH-2.0-*) ;;
    *) echo "The SSH server did not answer on ${ssh_port}."; fault=1 ;;
esac

if [ "$fault" != 0 ]; then
    echo
    if [ "$running" = yes ]; then
        echo "It was still running when it was asked."
    else
        echo "It was no longer running when it was asked."
    fi
    echo "What it said, without the first-start password or private key:"
    awk '
        /BEGIN OPENSSH PRIVATE KEY/ { skip = 1; next }
        /END OPENSSH PRIVATE KEY/   { skip = 0; next }
        skip                        { next }
        tolower($0) ~ /password/    { next }
        { print }
    ' "$tmp/console.log" || echo "(nothing at all)"
    exit 1
fi
