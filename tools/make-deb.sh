#!/bin/bash
# Собирает .deb-пакет 1cadmin из готового self-contained бинарника
# (результат dotnet publish -r linux-x64). В пакете нет зависимостей от .NET:
# рантайм внутри; rac/ras платформы 1С ставятся отдельно
# (tools/install-rac-ras.sh) и не являются жёсткой зависимостью.
#
# Использование:
#   bash make-deb.sh <путь/к/1cadmin> [версия] [выходной-каталог]
#   bash make-deb.sh publish/linux-x64/1cadmin 0.3.0 dist
#
# Результат: <выходной-каталог>/1cadmin_<версия>_amd64.deb
#   /opt/1cadmin/1cadmin      — бинарник
#   /usr/bin/1cadmin          — симлинк (запуск по имени)
#   /usr/share/doc, man/1     — документация
#
# Внутри контейнера/под root — просто запустить. На CI (не root) права
# root:root в пакете даёт флаг dpkg-deb --root-owner-group.
set -euo pipefail

bin=${1:?usage: make-deb.sh <1cadmin-binary> [version] [outdir]}
ver=${2:-0.0.0-local}
out=${3:-dist}
[ -x "$bin" ] || { echo "FAIL: $bin не найден или не исполняемый" >&2; exit 1; }

stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT

# --- DEBIAN/control ---------------------------------------------------------
mkdir -p "$stage/DEBIAN"
installed_size=$(du -sk "$bin" | cut -f1)
cat > "$stage/DEBIAN/control" <<EOF
Package: 1cadmin
Version: $ver
Section: admin
Priority: optional
Architecture: amd64
Installed-Size: $installed_size
Maintainer: Innokenty Dymbrylov <booterbrought@gmail.com>
Description: TUI-администратор кластеров 1С
 Сеансы, соединения, блокировки, информационные базы, рабочие процессы
 и серверы, параметры кластера — в текстовом интерфейсе терминала.
 Поддерживает несколько версий платформы одновременно.
 .
 Требует установленных утилит rac/ras платформы 1С
 (ставятся отдельно, например tools/install-rac-ras.sh).
EOF

# --- данные пакета -----------------------------------------------------------
mkdir -p "$stage/opt/1cadmin" "$stage/usr/bin" "$stage/usr/share/doc/1cadmin" "$stage/usr/share/man/man1"
install -m 755 "$bin" "$stage/opt/1cadmin/1cadmin"
ln -s /opt/1cadmin/1cadmin "$stage/usr/bin/1cadmin"

cat > "$stage/usr/share/doc/1cadmin/copyright" <<'EOF'
1cAdmin — TUI-администратор кластеров 1С

Copyright (C) 2026 Innokenty Dymbrylov

Исходный код: см. репозиторий проекта. Распространяется вместе с
исходными текстами; условия использования — с автором.
EOF

gzip -9n -c > "$stage/usr/share/man/man1/1cadmin.1.gz" <<'EOF'
.TH 1CADMIN 1 "2026" "1cAdmin" "Администрирование 1С"
.SH ИМЯ
1cadmin \- TUI-администратор кластеров 1С
.SH СИНТАКСИС
.B 1cadmin
.RI [ версия-терминал ]
.br
.B 1cadmin
.B \-\-smoke
.I каталог
.SH ОПИСАНИЕ
Текстовый интерфейс к утилитам rac/ras платформы 1С: сеансы, соединения,
блокировки, информационные базы, рабочие процессы и серверы, параметры
кластера. Конфигурация: ~/.config/1cAdmin/config.json
(на Windows: %APPDATA%\\1cAdmin\\config.json).
.TP
.B \-\-smoke \fIкаталог\fR
Режим без терминала: пройти все экраны на кластере из конфига и сложить
кадры *.ansi и smoke.log в указанный каталог (только чтение).
.SH ФАЙЛЫ
.TP
.I ~/.config/1cAdmin/config.json
Список кластеров и учётные данные.
.SH СМ. ТАКЖЕ
Утилиты платформы 1С rac(1), ras(1).
EOF

# --- сборка ------------------------------------------------------------------
mkdir -p "$out"
dpkg-deb --root-owner-group --build "$stage" "$out/1cadmin_${ver}_amd64.deb"
echo "Собран: $out/1cadmin_${ver}_amd64.deb"
