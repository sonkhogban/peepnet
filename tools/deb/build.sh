#!/bin/sh
set -eu

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
PUBLISH=$1
OUT=$2
VERSION=$(grep -oE '[0-9]+\.[0-9]+\.[0-9]+' "$ROOT/src/Peepnet.Core/PeepnetInfo.cs" | head -n 1)
STAGE=$(mktemp -d)
trap 'rm -rf "$STAGE"' EXIT

mkdir -p "$STAGE/DEBIAN" \
  "$STAGE/usr/lib/peepnet" \
  "$STAGE/usr/bin" \
  "$STAGE/usr/share/applications" \
  "$STAGE/usr/share/polkit-1/actions" \
  "$STAGE/usr/share/doc/peepnet" \
  "$STAGE/usr/share/man/man1" \
  "$STAGE/usr/share/lintian/overrides"
cp -r "$PUBLISH"/. "$STAGE/usr/lib/peepnet/"
mkdir -p "$STAGE/usr/lib/peepnet/geoip"
gzip -dc "$ROOT/tools/geoip/dbip-country-lite.mmdb.gz" > "$STAGE/usr/lib/peepnet/geoip/country.mmdb"
gzip -dc "$ROOT/tools/geoip/dbip-asn-lite.mmdb.gz" > "$STAGE/usr/lib/peepnet/geoip/asn.mmdb"

EBPF_DIR="$STAGE/usr/lib/peepnet/ebpf"
mkdir -p "$EBPF_DIR"
clang -O2 -g -target bpf -D__TARGET_ARCH_x86 -I/usr/include/x86_64-linux-gnu \
  -c "$ROOT/tools/ebpf/connect.bpf.c" -o "$EBPF_DIR/connect.bpf.o"
clang -O2 -g -static "$ROOT/tools/ebpf/peepnet-ebpf.c" -o "$EBPF_DIR/peepnet-ebpf" \
  /usr/lib/x86_64-linux-gnu/libbpf.a /usr/lib/x86_64-linux-gnu/libelf.a \
  /usr/lib/x86_64-linux-gnu/libzstd.a -lz
strip "$EBPF_DIR/peepnet-ebpf"

install -m 755 "$ROOT/tools/deb/peepnet" "$STAGE/usr/bin/peepnet"
install -m 644 "$ROOT/tools/deb/peepnet.desktop" "$STAGE/usr/share/applications/peepnet.desktop"
install -m 644 "$ROOT/tools/deb/io.github.sonkhogban.peepnet.policy" \
  "$STAGE/usr/share/polkit-1/actions/io.github.sonkhogban.peepnet.policy"
install -m 644 "$ROOT/tools/deb/copyright" "$STAGE/usr/share/doc/peepnet/copyright"
install -m 644 "$ROOT/tools/deb/lintian-overrides" "$STAGE/usr/share/lintian/overrides/peepnet"
sed "s/@VERSION@/$VERSION/" "$ROOT/tools/deb/peepnet.1" | gzip -9n > "$STAGE/usr/share/man/man1/peepnet.1.gz"
sed "s/@VERSION@/$VERSION/; s/@DATE@/$(date -u -R)/" "$ROOT/tools/deb/changelog" \
  | gzip -9n > "$STAGE/usr/share/doc/peepnet/changelog.gz"
for size in 16 24 32 48 64 128 256; do
  dir="$STAGE/usr/share/icons/hicolor/${size}x${size}/apps"
  mkdir -p "$dir"
  install -m 644 "$ROOT/build-icons/peepnet-$size.png" "$dir/peepnet.png"
done

sed "s/@VERSION@/$VERSION/" "$ROOT/tools/deb/control" > "$STAGE/DEBIAN/control"
find "$STAGE" -type d -exec chmod 755 {} +
find "$STAGE" -type f -exec chmod 644 {} +
chmod 755 "$STAGE/usr/bin/peepnet" "$STAGE/usr/lib/peepnet/Peepnet.App" \
  "$STAGE/usr/lib/peepnet/ebpf/peepnet-ebpf"

(cd "$STAGE" && find . -type f ! -path './DEBIAN/*' -exec md5sum {} + | sed 's#  \./#  #' > "$STAGE/DEBIAN/md5sums")

mkdir -p "$OUT"
dpkg-deb --build --root-owner-group "$STAGE" "$OUT/peepnet_${VERSION}_amd64.deb"
echo "пакет: $OUT/peepnet_${VERSION}_amd64.deb"
