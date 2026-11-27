#!/bin/bash
# Ставит фейковую «платформу 1С» для smoke-прогонов 1cAdmin без реального
# кластера (см. README, раздел «Проверка на Linux»). Запускать в контейнере:
#   tools/fake-1c/install.sh
set -e

ver=8.3.27.1936
dir=/opt/1cv8/x86_64/$ver
src="$(dirname "$(readlink -f "$0")")"

mkdir -p "$dir/data"
for f in rac ras; do
    sed 's/\r$//' "$src/$f" > "$dir/$f"   # страховка от CRLF после checkout на Windows
    chmod +x "$dir/$f"
done
for f in "$src"/data/*.txt; do
    sed 's/\r$//' "$f" > "$dir/data/$(basename "$f")"
done

mkdir -p ~/.config/1cAdmin
sed 's/\r$//' "$src/config.json" > ~/.config/1cAdmin/config.json
echo "fake platform installed: $dir, config: ~/.config/1cAdmin/config.json"
