#!/bin/bash
# Устанавливает ТОЛЬКО утилиты rac/ras из deb-дистрибутива платформы 1С
# (deb64_*.tar.gz) — без регистрации платформы в dpkg и без сервисов:
# ragent/rmngr/rphost/dbgs не ставятся. Годится для админ-машин и контейнеров.
#
# Использование:
#   bash install-rac-ras.sh /путь/deb64_8_3_17_1549.tar.gz
#
# Результат: /opt/1cv8/x86_64/<версия>/ — отдельный реальный каталог на версию,
# которую ищет 1cAdmin. Версии не мешают друг другу: файлы каждой лежат в
# собственном каталоге, установка новой ничего не перезатирает.
#
# Примечания:
# - rac/ras лежат в пакете 1c-enterprise83-server, не в common; libicu46
#   bundled там же, единственная системная зависимость — libtcmalloc-minimal4.
# - deb-пакеты «официально» ставят всё в общий каталог /opt/1C/v8.3/x86_64 —
#   поэтому версии там конфликтуют; этот скрипт разносит их по каталогам.
set -euo pipefail

[ $# -eq 1 ] || { echo "usage: $0 <deb64_*.tar.gz>" >&2; exit 1; }
tgz=$1
[ -r "$tgz" ] || { echo "Файл не найден или не читается: $tgz" >&2; exit 1; }

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# --- распаковка архива, поиск пакетов -------------------------------------
tar -xzf "$tgz" -C "$work"
common=$(find "$work" -name '1c-enterprise83-common_*_amd64.deb' | sort | head -1)
server=$(find "$work" -name '1c-enterprise83-server_*_amd64.deb' | sort | head -1)
if [ -z "$common" ] || [ -z "$server" ]; then
    echo "FAIL: в архиве нет пакетов 1c-enterprise83-common/server" >&2
    exit 1
fi

# версия из имени пакета: …server_8.3.17-1549_amd64.deb → 8.3.17.1549
version=$(basename "$server" | sed -n 's/^1c-enterprise83-server_\([0-9.]*\)-\([0-9]*\)_.*/\1.\2/p')
if [ -z "$version" ]; then
    echo "FAIL: не удалось определить версию из имени $(basename "$server")" >&2
    exit 1
fi

# --- системная зависимость утилит -----------------------------------------
if command -v apt-get >/dev/null 2>&1; then
    apt-get install -y libtcmalloc-minimal4 >/dev/null 2>&1 ||
        echo "Предупреждение: не удалось поставить libtcmalloc-minimal4 (выполните apt-get update и повторите)" >&2
else
    echo "Предупреждение: apt-get не найден — обеспечьте libtcmalloc_minimal.so.4 в системе" >&2
fi

# --- файлы обоих пакетов в отдельный каталог версии ------------------------
dpkg-deb -x "$common" "$work/x"
dpkg-deb -x "$server" "$work/x"

vdir="/opt/1cv8/x86_64/$version"
if [ -L "$vdir" ]; then
    # симлинк от старой схемы (общий каталог) — заменяем реальным каталогом
    rm -f "$vdir"
fi
mkdir -p "$vdir"
cp -a "$work/x/opt/1C/v8.3/x86_64/." "$vdir/"
rm -f "$vdir/ragent" "$vdir/rmngr" "$vdir/rphost" "$vdir/dbgs"

# если осталась общая папка от старой схемы/официальной установки — подсказка
if [ -d /opt/1C/v8.3/x86_64 ] && [ ! -e /opt/1C/v8.3/x86_64/rac ]; then
    echo "Примечание: старый общий каталог /opt/1C/v8.3/x86_64 без rac — можно удалить, если не нужен другим приложениям" >&2
fi

# --- самопроверка -----------------------------------------------------------
fail=0
for f in rac ras; do
    [ -x "$vdir/$f" ] || { echo "FAIL: нет исполняемого $vdir/$f" >&2; fail=1; }
done
missing=$(ldd "$vdir/rac" "$vdir/ras" 2>/dev/null | grep -c 'not found' || true)
if [ "$missing" -ne 0 ]; then
    echo "FAIL: неразрешённые зависимости ($missing), см. ldd $vdir/rac" >&2
    fail=1
fi
"$vdir/ras" >/dev/null 2>&1 || true   # баннер ras = бинарники запускаются

if [ "$fail" -eq 0 ]; then
    echo "Установлены rac/ras $version: $vdir (демонов нет)"
else
    exit 1
fi
