#!/usr/bin/env bash
# Tester för deploy/rk med attrapper för podman, systemctl och curl (ingen riktig Podman behövs).
# Kör:  deploy/tests/rk-test.sh
#
# Attrapperna håller ett litet "register" och "lokala images" i filer:
#   $T/registry/<ref>   image-id som finns att hämta
#   $T/tags/<ref>       lokala taggar -> image-id
#   $T/meta/<id>        version=…, cli=1, healthy=1
#   $T/running          image-id som tjänsten kör just nu
#   $T/calls.log        alla anrop
set -euo pipefail
KEEP=${KEEP:-0}

RK="$(cd "$(dirname "$0")/.." && pwd)/rk"
T=$(mktemp -d)
trap '[ "$KEEP" = 1 ] || rm -rf "$T"' EXIT
mkdir -p "$T/bin" "$T/registry" "$T/tags" "$T/meta" "$T/backups" "$T/state" "$T/quadlet" "$T/volumes/resurs-kapacitet-data" \
  "$T/containers" "$T/container-image"
echo "riktig databas" >"$T/volumes/resurs-kapacitet-data/resurs.db"

key() { printf '%s' "$1" | tr '/:' '__'; }

# ---------- attrapper ----------
cat >"$T/bin/podman" <<'EOF'
#!/usr/bin/env bash
set -euo pipefail
KEEP=${KEEP:-0}
T=__T__
key() { printf '%s' "$1" | tr '/:' '__'; }
echo "podman $*" >>"$T/calls.log"
resolve() { if [ -f "$T/tags/$(key "$1")" ]; then cat "$T/tags/$(key "$1")"; elif [ -f "$T/meta/$1" ]; then echo "$1"; else return 1; fi; }
meta() { grep "^$2=" "$T/meta/$1" 2>/dev/null | cut -d= -f2- || true; }
case "$1" in
  version) echo 5.0.0 ;;
  pull) [ -f "$T/registry/$(key "$2")" ] || { echo "finns inte: $2" >&2; exit 1; }; cp "$T/registry/$(key "$2")" "$T/tags/$(key "$2")" ;;
  tag) id=$(resolve "$2"); echo "$id" >"$T/tags/$(key "$3")" ;;
  untag) rm -f "$T/tags/$(key "$2")" ;;
  image)
    case "$2" in
      exists) resolve "$3" >/dev/null ;;
      inspect)
        fmt=$4; id=$(resolve "$5") || exit 125
        case "$fmt" in
          *'.Id'*) echo "$id" ;;
          *image.version*) v=$(meta "$id" version); echo "${v:-<no value>}" ;;
          *resurs-kapacitet.cli*) v=$(meta "$id" cli); echo "${v:-<no value>}" ;;
        esac ;;
      prune) ;;
    esac ;;
  volume)
    case "$2" in
      inspect) [ -d "$T/volumes/$5" ] && echo "$T/volumes/$5" ;;
      ls) ls "$T/volumes" ;;
    esac ;;
  run)
    # Leta upp image och kommando efter --entrypoint <x> <image>
    args=("$@"); img=""; rest=()
    for ((i = 0; i < ${#args[@]}; i++)); do
      if [ "${args[$i]}" = --entrypoint ]; then img=${args[$((i + 2))]}; rest=("${args[@]:$((i + 3))}"); break; fi
    done
    id=$(resolve "$img")
    vol=""
    for a in "$@"; do case "$a" in *:/data) vol=${a%%:/data} ;; esac; done
    echo "kör $(meta "$id" version) ${rest[*]}" >>"$T/calls.log"
    if [ "${rest[0]:-}" = -c ]; then
      # tar av hela datakatalogen: skapa .tgz-filen som skriptet ber om
      f=$(grep -oE '/backups/[^ ]+\.tgz' <<<"${rest[1]}" | head -1)
      [ -z "$f" ] || cp "$T/volumes/$vol/resurs.db" "$T/backups/${f#/backups/}"
      exit 0
    fi
    case "${rest[1]:-}" in
      --backup | --restore | --verify)
        # En image utan driftkommandon (före 1.5.0) skulle starta webbappen i stället – räkna det som fel.
        [ "$(meta "$id" cli)" = 1 ] || { echo "FEL: $(meta "$id" version) saknar driftkommandon" >>"$T/calls.log"; exit 1; } ;;
    esac
    case "${rest[1]:-}" in
      --backup)
        n="resurs-20261201-033000-${rest[2]}${rest[3]:+-${rest[3]}}.db"
        cp "$T/volumes/$vol/resurs.db" "$T/backups/$n"
        echo "/backups/$n" ;;
      --restore)
        cp "$T/backups/${rest[2]}" "$T/volumes/$vol/resurs.db" ;;
      --verify) [ -f "$T/backups/${rest[2]}" ] ;;
    esac ;;
  ps) for a in "$@"; do case "$a" in volume=*) cat "$T/containers/${a#volume=}" 2>/dev/null || true ;; esac; done ;;
  inspect) case "$3" in *Image*) cat "$T/container-image/${*: -1}" ;; *Pod*) echo pod-deploy ;; esac ;;
  rm) for f in "$T/containers/"*; do [ -f "$f" ] && sed -i "/^$2\$/d" "$f"; done ;;
  pod) echo "podman-pod $*" >>"$T/calls.log" ;;
  stop | images | logs | rmi | unshare) ;;
  *) echo "okänt podman-kommando: $*" >&2; exit 1 ;;
esac
EOF

cat >"$T/bin/systemctl" <<'EOF'
#!/usr/bin/env bash
T=__T__
key() { printf '%s' "$1" | tr '/:' '__'; }
[ "$1" = --user ] && shift
echo "systemctl $*" >>"$T/calls.log"
case "$1" in
  restart | start) cp "$T/tags/$(key localhost/resurs-kapacitet:current)" "$T/running" ;;
  stop) rm -f "$T/running" ;;
  is-active) [ -f "$T/running" ] && echo active || echo inactive ;;
esac
exit 0
EOF

cat >"$T/bin/curl" <<'EOF'
#!/usr/bin/env bash
T=__T__
url=${*: -1}
[ -f "$T/running" ] || exit 7
id=$(cat "$T/running")
grep -q '^healthy=1' "$T/meta/$id" || exit 22
case "$url" in
  */api/health) echo '{"status":"ok"}' ;;
  */api/version) echo "{\"version\":\"$(grep '^version=' "$T/meta/$id" | cut -d= -f2)\",\"commit\":null}" ;;
esac
EOF
printf '#!/bin/sh\nexit 0\n' >"$T/bin/loginctl"
sed -i "s|__T__|$T|" "$T/bin/podman" "$T/bin/systemctl" "$T/bin/curl"
chmod +x "$T/bin/"*
export PATH="$T/bin:$PATH"

cat >"$T/rk.env" <<EOF
RK_IMAGE=ghcr.io/test/resurs-kapacitet
RK_TAG=latest
RK_VARIANT=standard
RK_STATE_DIR=$T/state
RK_BACKUP_DIR=$T/backups
RK_QUADLET_DIR=$T/quadlet
RK_HEALTH_TIMEOUT=2
RK_HEALTH_INTERVAL=0
EOF
chmod 644 "$T/rk.env"
export RK_CONFIG="$T/rk.env"
touch "$T/quadlet/resurs-kapacitet.container" "$T/app.env"

# ---------- hjälpare ----------
image() { # <id> <version> <cli 0/1> <frisk 0/1>
  printf 'version=%s\ncli=%s\nhealthy=%s\n' "$2" "$3" "$4" >"$T/meta/$1"
}
publish() { echo "$2" >"$T/registry/$(key "ghcr.io/test/resurs-kapacitet:$1")"; } # <tagg> <id>
current() { cat "$T/tags/$(key localhost/resurs-kapacitet:current)" 2>/dev/null || echo -; }
previous() { cat "$T/tags/$(key localhost/resurs-kapacitet:previous)" 2>/dev/null || echo -; }
running() { cat "$T/running" 2>/dev/null || echo -; }
db() { cat "$T/volumes/resurs-kapacitet-data/resurs.db"; }

PASS=0
FAIL=0
check() { # <beskrivning> <förväntat> <faktiskt>
  if [ "$2" = "$3" ]; then
    PASS=$((PASS + 1))
    echo "  ok   $1"
  else
    FAIL=$((FAIL + 1))
    echo "  FEL  $1: väntade '$2', fick '$3'"
  fi
}
run_rk() { set +e; OUT=$("$RK" "$@" 2>&1); CODE=$?; set -e; }

# ---------- utgångsläge: 1.4.0 (utan CLI) körs ----------
image A 1.4.0 0 1
image B 1.5.0 1 1
image C 1.6.0 1 0 # trasig: blir aldrig frisk
echo A >"$T/tags/$(key localhost/resurs-kapacitet:current)"
echo A >"$T/running"
publish latest B
publish sha-bad C

echo "Uppgradering som lyckas (1.4.0 -> 1.5.0)"
run_rk upgrade --yes
check "avslutas med 0" 0 "$CODE"
check "nya versionen är current" B "$(current)"
check "gamla versionen sparas som previous" A "$(previous)"
check "tjänsten kör nya versionen" B "$(running)"
check "backup togs med den nya imagens CLI" 1 "$(grep -c 'kör 1.5.0 ResursKapacitet.Api.dll --backup fore-uppgradering 1.4.0-till-1.5.0' "$T/calls.log")"
check "backupfilen finns" 1 "$(find "$T/backups" -name '*-fore-uppgradering-1.4.0-till-1.5.0.db' | wc -l)"
check "tillstånd för rollback sparat" 1 "$(grep -c "PREV_BACKUP='resurs-20261201-033000-fore-uppgradering-1.4.0-till-1.5.0.db'" "$T/state/state.env")"

echo "Samma version igen gör ingenting"
: >"$T/calls.log"
run_rk upgrade
check "avslutas med 0" 0 "$CODE"
check "ingen ny backup" 0 "$(grep -c -- '--backup' "$T/calls.log" || true)"
check "ingen omstart" 0 "$(grep -c 'systemctl restart' "$T/calls.log" || true)"

echo "Uppgradering som misslyckas (1.5.0 -> trasig 1.6.0) rullas tillbaka"
echo "data från 1.5.0" >"$T/volumes/resurs-kapacitet-data/resurs.db"
: >"$T/calls.log"
run_rk upgrade sha-bad
check "avslutas med fel" 1 "$CODE"
check "meddelar tillbakarullning" 1 "$(grep -c 'har rullats tillbaka till 1.5.0' <<<"$OUT")"
check "1.5.0 är current igen" B "$(current)"
check "tjänsten kör 1.5.0" B "$(running)"
check "databasen återställdes och den misslyckade sparades" 1 "$(grep -c -- '^kör 1.6.0 ResursKapacitet.Api.dll --restore resurs-20261201-033000-fore-uppgradering-1.5.0-till-1.6.0.db misslyckad' "$T/calls.log")"
check "previous är fortfarande 1.4.0 (som före försöket)" A "$(previous)"
check "tillståndet för rollback är som före försöket" 1 "$(grep -c "fore-uppgradering-1.4.0-till-1.5.0.db" "$T/state/state.env")"
check "databasen har innehållet från före uppgraderingen" "data från 1.5.0" "$(db)"
check "loggen från den trasiga versionen sparades" 1 "$(find "$T/backups" -name 'misslyckad-uppgradering-*.log' | wc -l)"

echo "Manuell rollback (1.5.0 -> 1.4.0)"
: >"$T/calls.log"
echo "data från 1.4.0" >"$T/backups/resurs-20261201-033000-fore-uppgradering-1.4.0-till-1.5.0.db"
run_rk rollback --yes
check "avslutas med 0" 0 "$CODE"
check "1.4.0 är current" A "$(current)"
check "1.5.0 är previous" B "$(previous)"
check "tjänsten kör 1.4.0" A "$(running)"
check "återställning med 1.5.0:s CLI, nuvarande sparas som ersatt" 1 "$(grep -c 'kör 1.5.0 ResursKapacitet.Api.dll --restore resurs-20261201-033000-fore-uppgradering-1.4.0-till-1.5.0.db ersatt' "$T/calls.log")"
check "databasen är från före uppgraderingen" "data från 1.4.0" "$(db)"
check "ingen körning med en image utan driftkommandon" 0 "$(grep -c '^FEL:' "$T/calls.log" || true)"

echo "Återställning"
run_rk restore '../../etc/passwd;rm' --yes
check "konstiga filnamn avvisas" 1 "$CODE"
run_rk restore saknas.db --yes
check "saknad fil avvisas" 1 "$CODE"
: >"$T/calls.log"
run_rk restore resurs-20261201-033000-fore-uppgradering-1.5.0-till-1.6.0.db --yes
check "avslutas med 0" 0 "$CODE"
check "stoppar, återställer och startar i rätt ordning" "stop restore start" \
  "$(grep -oE '^systemctl (stop|start)|^kör .*--restore' "$T/calls.log" | sed 's/^systemctl //; s/^kör .*/restore/' | tr '\n' ' ' | sed 's/ $//')"
run_rk restore resurs-20261201-033000-fore-uppgradering-1.5.0-till-1.6.0.db
check "kräver bekräftelse utan --yes" 1 "$CODE"

# Kopian som README:s steg 1 tar (/root/resurs-data-kopia.tgz) – en fil utanför backupkatalogen.
echo "kopia från steg 1" >"$T/resurs-data-kopia.tgz"
: >"$T/calls.log"
run_rk restore "$T/resurs-data-kopia.tgz" --yes
check "återställning av .tgz utanför backupkatalogen lyckas" 0 "$CODE"
check "filen kopierades till backupkatalogen" "kopia från steg 1" "$(cat "$T/backups/resurs-data-kopia.tgz")"
check "nuvarande data sparas först, sedan packas kopian upp" 1 \
  "$(grep -cE '^kör .*tar czf /backups/resurs-data-[0-9-]+-fore-aterstallning\.tgz -C /data \. && find /data -mindepth 1 -delete && tar xzf /backups/resurs-data-kopia\.tgz -C /data' "$T/calls.log")"
check "en säkerhetskopia av nuläget finns" 1 "$(find "$T/backups" -name 'resurs-data-*-fore-aterstallning.tgz' | wc -l)"

echo "Installation vägrar ta en volym som en annan container använder"
echo gammal-compose-container >"$T/containers/resurs-kapacitet-data"
run_rk install --yes
check "avslutas med fel" 1 "$CODE"
check "hänvisar till rk adopt" 1 "$(grep -c "rk adopt" <<<"$OUT")"
rm -f "$T/containers/resurs-kapacitet-data"

echo "Adopt: ta över en installation gjord med docker-compose (1.4.0 på volymen deploy_resurs-data)"
# Ny server: inga rk-images, ingen tjänst. Bara compose-volymen och dess container finns.
rm -f "$T/tags/"* "$T/running" "$T/state/"* "$T/quadlet/"*
mv "$T/volumes/resurs-kapacitet-data" "$T/annan-volym"
mkdir -p "$T/volumes/deploy_resurs-data"
echo "produktionsdata" >"$T/volumes/deploy_resurs-data/resurs.db"
echo deploy_app_1 >"$T/containers/deploy_resurs-data"
echo A >"$T/container-image/deploy_app_1"
: >"$T/calls.log"
run_rk install --yes
check "rk install vägrar skapa en tom databas när data finns i en annan volym" 1 "$CODE"
check "och hänvisar till rk adopt med volymens namn" 1 "$(grep -c "deploy_resurs-data.*rk adopt" <<<"$OUT")"
check "ingenting hämtades eller startades" 0 "$(grep -cE 'podman pull|systemctl (restart|start)' "$T/calls.log" || true)"
: >"$T/calls.log"
run_rk adopt --yes
check "avslutas med 0" 0 "$CODE"
check "volymen sparas i konfigurationen" 1 "$(grep -c '^RK_VOLUME=deploy_resurs-data$' "$T/rk.env")"
check "full kopia (.tgz) togs innan något ändrades" 1 "$(find "$T/backups" -name 'resurs-data-*-fore-adopt.tgz' | wc -l)"
check "den gamla containern stoppades och togs bort" "stop rm" "$(grep -oE '^podman (stop|rm) .*deploy_app_1' "$T/calls.log" | awk '{print $2}' | tr '\n' ' ' | sed 's/ $//')"
check "ingen volym togs bort" 0 "$(grep -cE 'volume rm|rm -v|rm -f -v|prune --volumes' "$T/calls.log" || true)"
check "tjänstefilen skrevs" 1 "$(grep -c '^Volume=deploy_resurs-data:/data:Z$' "$T/quadlet/resurs-kapacitet.container")"
check "uppgraderades sedan till 1.5.0" B "$(running)"
check "1.4.0 finns kvar som previous" A "$(previous)"
check "backup före uppgraderingen från rätt volym" "produktionsdata" "$(cat "$T/backups/resurs-20261201-033000-fore-uppgradering-1.4.0-till-1.5.0.db")"
check "datan är orörd" "produktionsdata" "$(cat "$T/volumes/deploy_resurs-data/resurs.db")"
check "compose-podden (som håller porten) togs bort" 1 "$(grep -c '^podman pod rm -f pod-deploy' "$T/calls.log")"

echo
echo "$PASS ok, $FAIL fel"
[ "$FAIL" -eq 0 ]
