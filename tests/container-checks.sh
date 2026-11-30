#!/bin/sh
set -eu
# Run the tests against DLLs shipped in the image, not build-host copies.
mkdir -p /tmp/checks
cp /checks/Tong.Adapter.Tests.dll /checks/Tong.Adapter.Tests.deps.json /checks/Tong.Adapter.Tests.runtimeconfig.json /tmp/checks/
for assembly in /opt/lagrange/*.dll; do
    ln -s "$assembly" "/tmp/checks/${assembly##*/}"
done
exec dotnet /tmp/checks/Tong.Adapter.Tests.dll --container-smoke
