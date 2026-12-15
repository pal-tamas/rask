# shellcheck disable=SC2154 # the settings (server, root, ...) are assigned above this text by the CLI, or read from $envfile
# `rask db backup|backups|verify-backup --remote`'s box side for PostgreSQL (src/Rask.Cli/Rehearsal/pg-backup.sh). The box
# takes a PostgreSQL database's backups, not the app: WAL is the whole cluster's (one server holds every app's database),
# and the tools must be the server's own version, so they run INSIDE the server's container (docker exec), and the host
# sends what they wrote off the box. Two ways it runs, as root:
#
#   ssh deploy@box sudo bash -c '<settings + this script>' pg-backup <step> [args]     the CLI, one step a call
#   /usr/local/lib/rask/pg-backup.sh <server> <step> [args]                              cron (/etc/cron.d/rask-pg-backup)
#
#   setup <db> <yes|no> <file|->  the server's archiving set (ALTER SYSTEM; archive_mode needs a restart, done only with
#                                 yes), the directories, this script and the cron file installed, <db> registered, the
#                                 destination/heartbeat taken from <file> (uploaded owner-only, removed here); then doctor
#   doctor                        every setting and the archive's health; exit 1 when anything is wrong
#   base                          a physical base backup of the cluster (pg_basebackup, tar, zstd on the server, the WAL
#                                 it needs inside), checked with pg_verifybackup; then ship
#   dump <db> <full|copy> <label|->  pg_dump -Fc of one database, checked (pg_restore --list); then ship
#   dump-all                      a full dump of every registered database
#   ship                          the archived WAL compressed, everything not sent yet sent oldest first, the box's own
#                                 copies pruned, the heartbeat pinged when nothing is left unsent and the archiver is well
#   list <db> <file|->            the backups of <db> at the destination (the read SAS in <file>), and the archive's state
#   verify <db> <file|->          the newest dump of <db> restored into <db>_verify_<stamp>, checked, dropped
#   restore <db> <at|-> <plan|go> the newest base backup that ended before <at> (UTC, 2026-12-03T09:15:00Z; - for the
#                                 newest archived moment) replayed through the archived WAL in a throwaway server of the
#                                 same image, <db> taken out of it into <db>_restore_<stamp>, checked, swapped in; the one it
#                                 replaces kept as <db>_before_<stamp>. plan says what it would do and changes nothing
#   copy <db>                     a fresh copy of <db> as <db>_rehearsal_<stamp> (pg_dump | pg_restore), its name the last
#                                 line: what a deploy rehearses its migrations on
#   drop-copy <db> <name>         drops a copy these steps made: <db>_<rehearsal|verify|restore|before>_<14 digits>
#
# The box can add backups, never read, change or delete them: the SAS it keeps may only create (sp=c), every write says
# If-None-Match: *. A read SAS is given for one command and removed after it. Nothing here ever names an app's database
# to drop: only <db>_<rehearsal|verify|restore|before>_<14 digits>; a restore renames <db> only once its copy checked.
set -euo pipefail

die() { echo "pg-backup: $*" >&2; exit 2; }
say() { echo "== $*"; }

# Installed (cron): the server is the first argument and the settings come from its env file.
if [[ -z "${server:-}" ]]; then
  server="${1:?usage: pg-backup.sh <server> <step> [args]}"; shift
fi
[[ "$server" =~ ^[A-Za-z0-9][A-Za-z0-9_.-]{0,62}$ ]] || die "'$server' is no container's name"
root="${root:-/srv/postgres/backup}"              # the host's side of the server's /backup
envfile="${envfile:-/etc/rask/pg-backup-$server.env}"
installed="${installed:-/usr/local/lib/rask/pg-backup.sh}"
cronfile="${cronfile:-/etc/cron.d/rask-pg-backup}"
log="${log:-/var/log/rask-pg-backup.log}"
in=/backup                                         # the same directory inside the server
pg_uid=999                                         # the server's postgres user (999 on Debian images, 70 on Alpine): read in main

BACKUP_URL="" BACKUP_SAS="" HEARTBEAT_URL="" DATABASES="" KEEP_DAYS=2 RETENTION_DAYS=30
# shellcheck source=/dev/null
[[ -f "$envfile" ]] && . "$envfile"

db_ok() { [[ "$1" =~ ^[A-Za-z_][A-Za-z0-9_]{0,62}$ ]] || die "'$1' is no database name backups handle"; }
verify_ok() { [[ "$1" =~ ^[A-Za-z_][A-Za-z0-9_]{0,40}_verify_[0-9]{14}$ ]] || die "'$1' is no verification copy's name: refused"; }
# <name> is a copy of <db> these steps make, and fits a database's name (63 bytes): else refused, before any DROP or rename.
copy_ok() { [[ "$2" =~ ^${1}_(rehearsal|verify|restore|before)_[0-9]{14}$ && ${#2} -le 63 ]] || die "'$2' is no copy of $1 backups make: refused"; }
at_ok() { [[ "$1" == - || "$1" =~ ^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$ ]] || die "'$1' is no moment: 2026-12-03T09:15:00Z (UTC)"; }

# psql as postgres over the server's own socket (trust inside the container): no password anywhere.
pg() { docker exec -i -u postgres "$server" psql -X -q -At -v ON_ERROR_STOP=1 "$@"; }
in_server() { docker exec -u postgres "$server" "$@"; }

stamp() { date -u +%Y%m%dT%H%M%SZ; }

# Lines holding a dump's name, oldest first by the moment in the name (a database's name may hold '_' too).
by_stamp() { sed -E 's/^(.*_(full|copy)_([0-9]{8}T[0-9]{6}Z).*)$/\3 \1/' | LC_ALL=C sort | cut -d' ' -f2-; }

# A file the CLI uploaded into the sudo user's home (owner-only), named .rask-pg-backup-<32 hex>.env; its path.
uploaded() {
  [[ "$1" =~ ^\.rask-pg-backup-[0-9a-f]{32}\.env$ ]] || die "'$1' is no uploaded settings file"
  local home; home="$(getent passwd "${SUDO_USER:-root}" | cut -d: -f6)"
  [[ -f "$home/$1" ]] || die "$home/$1 is not there"
  echo "$home/$1"
}
lock() { exec 9>"/run/rask-pg-backup-$server.lock"; flock -w "${1:-600}" 9 || die "another backup of $server holds the lock"; }

# ---------------------------------------------------------------------------------------------------------- destination
# BACKUP_URL is an Azure Blob container URL with an optional folder (https://acct.blob.core.windows.net/backups/shop), or a
# directory (a mounted disk).
is_blob() { [[ "$BACKUP_URL" == http://* || "$BACKUP_URL" == https://* ]]; }
describe() { if is_blob; then echo "${BACKUP_URL%%\?*}"; else echo "$BACKUP_URL"; fi; }

blob_parts() {                                      # sets account_url, container, folder
  local base="${BACKUP_URL%/}" scheme host rest
  scheme="${base%%://*}"; rest="${base#*://}"; host="${rest%%/*}"; rest="${rest#"$host"}"; rest="${rest#/}"
  [[ -n "$rest" ]] || die "BACKUP_URL names no container"
  account_url="$scheme://$host"; container="${rest%%/*}"; folder=""
  [[ "$rest" == */* ]] && folder="${rest#*/}/"
  return 0
}

b64md5() { openssl dgst -md5 -binary "$1" | openssl base64 -A; }

# One file to <path>. Up to 256 MiB in one PUT; past it in 100 MiB blocks and a block list, so no size is too big.
# 201 is sent; 409 (or 412) is there already - sent before, the answer lost - and counts as sent.
put_blob() {
  local file="$1" path="$2" url code size
  blob_parts; url="$account_url/$container/$folder$path"
  size=$(stat -c %s "$file")
  if (( size <= 268435456 )); then
    code="$(curl -sS --retry 3 -o /dev/null -w '%{http_code}' -X PUT -T "$file" -H "x-ms-blob-type: BlockBlob" \
      -H "x-ms-version: 2023-11-03" -H "If-None-Match: *" -H "Content-MD5: $(b64md5 "$file")" "$url?$BACKUP_SAS")" || code="${code:-000}"
  else
    local parts list="" i=0 id part
    parts="$(mktemp -d)"; split -b 104857600 -d -a 5 "$file" "$parts/p"
    for part in "$parts"/p*; do
      id="$(printf 'rask-%08d' "$i" | openssl base64 -A)"; i=$((i + 1))
      code="$(curl -sS --retry 3 -o /dev/null -w '%{http_code}' -X PUT -T "$part" -H "x-ms-version: 2023-11-03" \
        -H "Content-MD5: $(b64md5 "$part")" "$url?comp=block&blockid=$(printf '%s' "$id" | sed 's/=/%3D/g;s/+/%2B/g;s/\//%2F/g')&$BACKUP_SAS")" || code="${code:-000}"
      [[ "$code" == 201 ]] || { rm -rf "$parts"; echo "$code"; return; }
      list+="<Latest>$id</Latest>"
    done
    rm -rf "$parts"
    code="$(curl -sS --retry 3 -o /dev/null -w '%{http_code}' -X PUT -H "x-ms-version: 2023-11-03" -H "If-None-Match: *" \
      -H "Content-Type: application/xml" --data-binary "<?xml version=\"1.0\" encoding=\"utf-8\"?><BlockList>$list</BlockList>" \
      "$url?comp=blocklist&$BACKUP_SAS")" || code="${code:-000}"
  fi
  echo "$code"
}

send() {                                            # <file> <path>: 0 when the destination holds it
  local file="$1" path="$2" code
  if is_blob; then
    code="$(put_blob "$file" "$path")"
    [[ "$code" == 201 || "$code" == 409 || "$code" == 412 ]] || { echo "$(date -Is) sending $(basename "$file") failed (HTTP $code); it goes again with the next run" >&2; return 1; }
  else
    install -d -m 750 "$BACKUP_URL/$(dirname "$path")"
    [[ -e "$BACKUP_URL/$path" ]] || { cp "$file" "$BACKUP_URL/$path.part" && mv "$BACKUP_URL/$path.part" "$BACKUP_URL/$path"; } \
      || { echo "$(date -Is) copying $(basename "$file") to $BACKUP_URL failed; it goes again with the next run" >&2; return 1; }
  fi
}

# Every path at the destination under <prefix>, one a line (the read SAS in READ_SAS on Azure Blob).
list_destination() {
  local prefix="$1"
  if ! is_blob; then
    [[ -d "$BACKUP_URL/$prefix" ]] || return 0
    (cd "$BACKUP_URL" && find "$prefix" -type f ! -name '*.part' | LC_ALL=C sort)
    return 0
  fi
  [[ -n "${READ_SAS:-}" ]] || die "listing Azure Blob needs the read SAS: RASK_BACKUP_READ_SAS='sp=rl…' rask db backups --remote"
  blob_parts
  local marker="" page
  while :; do
    page="$(curl -fsS --retry 3 -H "x-ms-version: 2023-11-03" \
      "$account_url/$container?restype=container&comp=list&prefix=$folder$prefix&maxresults=5000${marker:+&marker=$marker}&$READ_SAS")" \
      || die "the destination refused the listing (is the read SAS sp=rl and unexpired?)"
    grep -o '<Name>[^<]*</Name>' <<< "$page" | sed -e 's/<[^>]*>//g' -e "s|^$folder||"
    marker="$(grep -o '<NextMarker>[^<]*</NextMarker>' <<< "$page" | sed 's/<[^>]*>//g' || true)"
    [[ -n "$marker" ]] || break
  done
}

download() {                                        # <path> <file>
  if is_blob; then
    blob_parts
    curl -fsS --retry 3 -o "$2" "$account_url/$container/$folder$1?$READ_SAS" || die "could not download $1"
  else
    cp "$BACKUP_URL/$1" "$2"
  fi
}

# --------------------------------------------------------------------------------------------------------- where it goes
# dump/<db>_<kind>_<stamp>[_label].dump      -> <db>/<yyyy>/<MM>/<file>                (the app's own backups' layout)
# base/<stamp>/<file>                        -> postgres-<server>/base/<yyyy>/<MM>/<stamp>/<file>
# ship/wal/<segment>.zst                     -> postgres-<server>/wal/<timeline+log>/<segment>.zst
# ship/wal/<timeline>.history.zst            -> postgres-<server>/wal/history/<file>
path_of() {
  local file="$1" name s
  name="$(basename "$file")"
  case "$file" in
    "$root"/dump/*|"$root"/restore/*)
      [[ "$name" =~ ^([A-Za-z_][A-Za-z0-9_]*)_(full|copy)_([0-9]{8}T[0-9]{6}Z) ]] || die "'$name' is no dump's name"
      s="${BASH_REMATCH[3]}"; echo "${BASH_REMATCH[1]}/${s:0:4}/${s:4:2}/$name" ;;
    "$root"/base/*) s="$(basename "$(dirname "$file")")"; echo "postgres-$server/base/${s:0:4}/${s:4:2}/$s/$name" ;;
    "$root"/ship/wal/*.history.zst) echo "postgres-$server/wal/history/$name" ;;
    "$root"/ship/wal/*) echo "postgres-$server/wal/${name:0:16}/$name" ;;
    *) die "no destination path for $file" ;;
  esac
}

# ------------------------------------------------------------------------------------------------------------- settings
# name|wanted|what - doctor checks each; setup writes the ones ALTER SYSTEM may (not wal_level: replica is the default).
checks=(
  "wal_level|replica logical|WAL a base backup and the archive can be restored from"
  "archive_mode|on always|the server archives every WAL segment (a restart sets it)"
  "archive_library|basic_archive|the server's own crash-safe archiver, no shell in the path"
  "basic_archive.archive_directory|$in/wal|where the server archives, the host's $root/wal"
  "archive_timeout|900|a segment at least every 15 minutes: the most a lost box costs"
  "full_page_writes|on|torn pages repaired from the WAL"
  "data_checksums|on|every page checked as it is read (set by initdb only)"
)
writes=("archive_mode=on" "archive_library=basic_archive" "basic_archive.archive_directory=$in/wal" "archive_timeout=900")

setting() { pg -c "SELECT coalesce(current_setting('$1', true), '')"; }
source_of() { pg -c "SELECT coalesce((SELECT source FROM pg_settings WHERE name = '$1'), '')"; }

doctor() {
  local bad=0 line name wanted what is
  say "PostgreSQL $(setting server_version) in $server"
  for line in "${checks[@]}"; do
    IFS='|' read -r name wanted what <<< "$line"
    is="$(setting "$name")"; [[ "$name" == archive_timeout ]] && is="$(pg -c "SELECT setting FROM pg_settings WHERE name = 'archive_timeout'")"
    if [[ " $wanted " == *" $is "* ]]; then echo "   $name = $is"
    else
      echo "!! $name = '${is}', wanted ${wanted// / or }: $what"
      [[ "$(source_of "$name")" == "command line" ]] && echo "!!   it is set on the container's command line (-c), which wins over ALTER SYSTEM: change it there"
      bad=1
    fi
  done
  local pending; pending="$(pg -c "SELECT string_agg(name, ', ') FROM pg_settings WHERE pending_restart")"
  [[ -z "$pending" ]] || { echo "!! waiting for a restart of $server: $pending (rask db backup --remote --setup --yes)"; bad=1; }
  if docker inspect -f '{{range .Mounts}}{{println .Destination .Source}}{{end}}' "$server" | grep -qx "$in $root"; then
    echo "   $in is $root"
  else
    echo "!! $server has no $in mount of $root: recreate it with -v $root:$in (the server's own setup)"; bad=1
  fi
  local failed last_ok last_bad ready
  IFS='|' read -r failed last_ok last_bad <<< "$(pg -c "SELECT failed_count, coalesce(to_char(last_archived_time AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS\"Z\"'), 'never'), coalesce(last_failed_time > coalesce(last_archived_time, '-infinity'), false) FROM pg_stat_archiver")"
  # shellcheck disable=SC2016 # $PGDATA is the server container's, expanded there
  ready="$(in_server sh -c 'ls "$PGDATA/pg_wal/archive_status" 2>/dev/null | grep -c "\.ready$" || true')"
  echo "   archived last: $last_ok; failures since start: $failed; waiting to archive: $ready"
  [[ "$last_bad" == f ]] || { echo "!! the archiver's last attempt failed: see docker logs $server"; bad=1; }
  (( ready <= 10 )) || { echo "!! $ready WAL segments wait to be archived"; bad=1; }
  local unsent; unsent="$(find "$root" -name '*.unsent' 2>/dev/null | wc -l)"
  echo "   not sent yet: $unsent; destination: $(describe)"
  (( unsent <= 20 )) || { echo "!! $unsent backups wait to be sent"; bad=1; }
  [[ -n "$BACKUP_URL" ]] || { echo "!! no destination: nothing leaves the box ($envfile)"; bad=1; }
  [[ -n "$HEARTBEAT_URL" ]] || { echo "!! no heartbeat: nobody hears of a backup that stops ($envfile)"; bad=1; }
  local newest
  newest="$(find "$root/base" -mindepth 1 -maxdepth 1 -type d -printf '%f\n' 2>/dev/null | LC_ALL=C sort | tail -1)"
  echo "   newest base backup on the box: ${newest:-none}; databases: ${DATABASES:-none}"
  [[ -f "$cronfile" ]] || { echo "!! no $cronfile: nothing is scheduled"; bad=1; }
  echo "   disk: $(df -h --output=avail,pcent "$root" | tail -1 | awk '{print $1 " free (" $2 " used)"}')"
  return "$bad"
}

setup() {
  local db="$1" yes="$2" upload="$3"
  db_ok "$db"
  [[ "$yes" == yes || "$yes" == no ]] || die "setup takes yes or no"
  docker inspect "$server" >/dev/null 2>&1 || die "no container $server on this box"
  in_server postgres --version >/dev/null || die "$server is no PostgreSQL server"
  install -d -m 755 "$(dirname "$envfile")" "$(dirname "$installed")"

  # The destination and the heartbeat: what was uploaded wins, then what the file had.
  if [[ "$upload" != - ]]; then
    upload="$(uploaded "$upload")"
    local key value
    while IFS='=' read -r key value; do
      case "$key" in BACKUP_URL) BACKUP_URL="$value" ;; BACKUP_SAS) BACKUP_SAS="$value" ;; HEARTBEAT_URL) HEARTBEAT_URL="$value" ;; esac
    done < "$upload"
    rm -f "$upload"
  fi
  [[ " $DATABASES " == *" $db "* ]] || DATABASES="${DATABASES:+$DATABASES }$db"
  ( umask 077
    printf 'BACKUP_URL=%q\nBACKUP_SAS=%q\nHEARTBEAT_URL=%q\nDATABASES=%q\nKEEP_DAYS=%q\nRETENTION_DAYS=%q\n' \
      "$BACKUP_URL" "$BACKUP_SAS" "$HEARTBEAT_URL" "$DATABASES" "$KEEP_DAYS" "$RETENTION_DAYS" > "$envfile.new"
    mv "$envfile.new" "$envfile" )
  say "settings in $envfile: destination $(describe), databases $DATABASES"

  # This script, for cron. The CLI that ran setup last is the one cron runs.
  [[ -n "${script_b64:-}" ]] || die "setup runs from the CLI (it installs the script it brings)"
  { echo '#!/usr/bin/env bash'; base64 -d <<< "$script_b64"; } > "$installed.new"; chmod 755 "$installed.new"; mv "$installed.new" "$installed"
  ( umask 022
    cat > "$cronfile.new" <<CRON
# $cronfile - PostgreSQL backups of $server ($installed; written by rask db backup --remote --setup). Host time.
# Rask's apps back themselves up on SQL Server; on PostgreSQL the box does (the WAL is the whole server's), so cron does.
SHELL=/bin/bash
PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
*/5 * * * *  root  $installed $server ship      >> $log 2>&1
15 2 * * *   root  $installed $server base      >> $log 2>&1
35 2 * * *   root  $installed $server dump-all  >> $log 2>&1
0 4 * * 0    root  $installed $server drill     >> $log 2>&1
CRON
    mv "$cronfile.new" "$cronfile" )
  say "installed $installed and $cronfile"

  local w name value changed=0
  for w in "${writes[@]}"; do
    name="${w%%=*}"; value="${w#*=}"
    if [[ "$(pg -c "SELECT coalesce((SELECT setting FROM pg_settings WHERE name = '$name'), current_setting('$name', true), '')")" != "$value" ]]; then
      pg -c "ALTER SYSTEM SET $name = '$value'" >/dev/null; echo "   ALTER SYSTEM SET $name = '$value'"; changed=1
    fi
  done
  (( changed )) && pg -c "SELECT pg_reload_conf()" >/dev/null
  if [[ -n "$(pg -c "SELECT string_agg(name, ', ') FROM pg_settings WHERE pending_restart")" ]]; then
    if [[ "$yes" == yes ]]; then
      say "restarting $server (archive_mode takes effect only at a start); every app on it reconnects"
      docker restart -t 60 "$server" >/dev/null
      local _; for _ in $(seq 1 60); do in_server pg_isready -q && break; sleep 2; done
      in_server pg_isready -q || die "$server did not come back in 120 s"
    else
      say "$server must restart for archive_mode: every app on it reconnects. Run again with --yes when that may happen."
    fi
  fi
  doctor
}

# ----------------------------------------------------------------------------------------------------------- the backups
disk_guard() {                                      # <bytes wanted>
  local free; free=$(df --output=avail -B1 "$root" | tail -1 | tr -d '[:space:]')
  (( free > $1 )) || die "only $((free / 1048576)) MB free beside the backups, about $(($1 / 1048576)) MB wanted"
}

mark() { [[ -z "$BACKUP_URL" ]] || touch "$1.unsent"; }   # with no destination nothing waits to go

base() {
  lock
  local s dir size; s="$(stamp)"; dir="$root/base/$s"
  size="$(pg -c "SELECT sum(pg_database_size(datname)) FROM pg_database")"
  disk_guard $((size * 2))
  install -d -o "$pg_uid" -g "$pg_uid" -m 750 "$dir"
  local t0; t0=$(date +%s)
  say "base backup of $server ($((size / 1048576)) MB of databases) into $dir"
  in_server pg_basebackup -D "$in/base/$s" -Ft --compress=server-zstd:3 -X fetch --checkpoint=fast \
    --manifest-checksums=SHA256 --label="rask $s" --no-password || { rm -rf "$dir"; die "pg_basebackup failed"; }
  in_server pg_verifybackup --no-parse-wal "$in/base/$s" >/dev/null || { rm -rf "$dir"; die "pg_verifybackup refused the base backup"; }
  printf '{"server_version":"%s","server_version_num":%s,"image":"%s","system_identifier":"%s","taken":"%s"}\n' \
    "$(setting server_version)" "$(setting server_version_num)" "$(docker inspect -f '{{.Image}}' "$server")" \
    "$(pg -c "SELECT system_identifier FROM pg_control_system()")" "$s" > "$dir/base.json"
  local f; for f in "$dir"/*; do mark "$f"; done
  echo "   taken and verified in $(( $(date +%s) - t0 )) s: $(du -sh "$dir" | cut -f1)"
  ship_locked
}

dump() {
  local db="$1" kind="$2" label="$3"
  db_ok "$db"
  [[ "$kind" == full || "$kind" == copy ]] || die "a dump is full or copy"
  [[ "$label" == - || "$label" =~ ^[a-z0-9][a-z0-9-]{0,39}$ ]] || die "'$label' is no label"
  [[ "$(pg -c "SELECT count(*) FROM pg_database WHERE datname = '$db'")" == 1 ]] || die "$server has no database $db"
  lock
  local name file size
  name="${db}_${kind}_$(stamp)$([[ "$label" == - ]] || echo "_$label").dump"; file="$root/dump/$name"
  size="$(pg -c "SELECT pg_database_size('$db')")"
  disk_guard "$size"
  # A dump waits a minute at most for a table lock: a migration never queues behind it, and the next run tries again.
  in_server pg_dump -Fc -Z zstd:3 --lock-wait-timeout=60s -d "$db" -f "$in/dump/$name.part" || { rm -f "$file.part"; die "pg_dump of $db failed"; }
  in_server pg_restore --list "$in/dump/$name.part" >/dev/null || { rm -f "$file.part"; die "the dump of $db does not read back"; }
  mv "$file.part" "$file"; mark "$file"
  ship_locked
  if [[ -e "$file.unsent" ]]; then
    echo "Backed up $db as $name, but it could not be sent to $(describe); it stays on the box and goes with the next run." >&2
    return 1
  fi
  if [[ -z "$BACKUP_URL" ]]; then echo "Backed up $db to $file - no destination, so it stays on this box."
  else echo "Backed up $db to $(describe)/$(path_of "$file")."; fi
}

dump_all() { local db; for db in $DATABASES; do dump "$db" full - || true; done; }

# The archived WAL compressed for sending; the raw segments stay for a quick restore from the box.
compress_wal() {
  local f name
  for f in "$root"/wal/*; do
    [[ -f "$f" ]] || continue
    name="$(basename "$f")"
    [[ "$name" =~ ^[0-9A-F]{24}(\.partial|\.[0-9A-F]{8}\.backup)?$|^[0-9A-F]{8}\.history$ ]] || continue
    [[ -e "$root/ship/wal/$name.zst" || -e "$root/wal/.sent/$name" ]] && continue
    zstd -q -T0 -f "$f" -o "$root/ship/wal/$name.zst.part" && mv "$root/ship/wal/$name.zst.part" "$root/ship/wal/$name.zst"
    mark "$root/ship/wal/$name.zst"
  done
}

ship_locked() {
  install -d -m 750 "$root/wal/.sent"
  compress_wal
  failed=0
  if [[ -n "$BACKUP_URL" ]]; then
    local marker file
    while IFS= read -r marker; do
      file="${marker%.unsent}"
      if send "$file" "$(path_of "$file")"; then
        rm -f "$marker"
        echo "$(date -Is) -> $(path_of "$file") ($(stat -c %s "$file") bytes)"
        # a sent WAL file: its compressed copy goes, the raw one is remembered as sent
        if [[ "$file" == "$root"/ship/wal/* ]]; then touch "$root/wal/.sent/$(basename "${file%.zst}")"; rm -f "$file"; fi
      else
        failed=1; break                             # oldest first: one that cannot go holds back the ones after it
      fi
    done < <(find "$root" -name '*.unsent' -printf '%T@ %p\n' | LC_ALL=C sort -n | cut -d' ' -f2-)
  fi
  prune
}

# The box keeps KEEP_DAYS of its own (for a quick restore without the destination) and every one not sent yet; a
# directory destination keeps RETENTION_DAYS (Azure Blob: the storage account's lifecycle rule - the SAS cannot delete).
prune() {
  local f
  find "$root/dump" -maxdepth 1 -name '*.dump' -mtime +"$KEEP_DAYS" 2>/dev/null | while IFS= read -r f; do [[ -e "$f.unsent" ]] || rm -f "$f"; done
  find "$root/base" -mindepth 1 -maxdepth 1 -type d -mtime +"$KEEP_DAYS" 2>/dev/null | while IFS= read -r f; do
    compgen -G "$f/*.unsent" >/dev/null || rm -rf "$f"
  done
  # raw WAL older than the oldest base kept, once sent (its marker in .sent)
  local oldest; oldest="$(find "$root/base" -mindepth 1 -maxdepth 1 -type d -printf '%T@\n' 2>/dev/null | LC_ALL=C sort -n | head -1 | cut -d. -f1)"
  if [[ -n "$oldest" ]]; then
    find "$root/wal" -maxdepth 1 -type f ! -newermt "@$oldest" 2>/dev/null | while IFS= read -r f; do
      if [[ -e "$root/wal/.sent/$(basename "$f")" ]]; then rm -f "$f" "$root/wal/.sent/$(basename "$f")"; fi
    done
  fi
  if [[ -n "$BACKUP_URL" ]] && ! is_blob && [[ -d "$BACKUP_URL" ]]; then
    find "$BACKUP_URL" -type f -mtime +"$RETENTION_DAYS" -delete 2>/dev/null || true
  fi
}

archiver_well() {
  local last_bad ready
  last_bad="$(pg -c "SELECT coalesce(last_failed_time > coalesce(last_archived_time, '-infinity'), false) FROM pg_stat_archiver")"
  # shellcheck disable=SC2016 # $PGDATA is the server container's, expanded there
  ready="$(in_server sh -c 'ls "$PGDATA/pg_wal/archive_status" 2>/dev/null | grep -c "\.ready$" || true')"
  [[ "$(setting archive_mode)" == on && "$last_bad" == f ]] && (( ready <= 10 ))
}

ship() {
  lock
  ship_locked
  [[ -n "$HEARTBEAT_URL" ]] || { echo "$(date -Is) no HEARTBEAT_URL in $envfile: nobody hears of a backup that stops" >&2; exit 1; }
  (( failed == 0 )) || exit 1
  archiver_well || { echo "$(date -Is) the archiver is not well (rask db backups --remote says why): no heartbeat" >&2; exit 1; }
  curl -fsS -m 10 --retry 2 "$HEARTBEAT_URL" >/dev/null || true
}

read_secrets() {                                    # <file|->: the read SAS for this one command, then the file goes
  READ_SAS=""
  [[ "$1" == - ]] && return 0
  local file; file="$(uploaded "$1")"
  READ_SAS="$(sed -n 's/^READ_SAS=//p' "$file")"
  rm -f "$file"
}

list() {
  local db="$1"; db_ok "$db"; read_secrets "$2"
  say "$db's backups at $(describe)"
  local path name
  while IFS= read -r path; do
    name="$(basename "$path")"
    [[ "$name" =~ ^${db}_(full|copy)_([0-9]{8}T[0-9]{6}Z)(_([a-z0-9-]+))?\.dump$ ]] || continue
    printf '%s-%s-%s %s:%s:%sZ  %-4s  %-12s  %s\n' "${BASH_REMATCH[2]:0:4}" "${BASH_REMATCH[2]:4:2}" "${BASH_REMATCH[2]:6:2}" \
      "${BASH_REMATCH[2]:9:2}" "${BASH_REMATCH[2]:11:2}" "${BASH_REMATCH[2]:13:2}" "${BASH_REMATCH[1]}" "${BASH_REMATCH[4]:--}" "$path"
  done < <(list_destination "$db/" | by_stamp)
  local bases; bases="$(list_destination "postgres-$server/base/" | grep -c '/base\.json$' || true)"
  say "the server's base backups at the destination: $bases"
  doctor || true
}

# ----------------------------------------------------------------------------------------------------------- the check
# Every table's exact count, every constraint validated, every page and index entry checked (pg_amcheck).
check() {
  local copy="$1" bad=0
  echo "== every table's rows"
  printf '%s\n' "SELECT format('SELECT %L || ''|'' || count(*) FROM %I.%I', n.nspname || '.' || c.relname, n.nspname, c.relname)
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\_toast%'
    ORDER BY 1 \gexec" | pg -d "$copy" | LC_ALL=C sort | sed 's/^/   /'
  local invalid; invalid="$(pg -d "$copy" -c "SELECT string_agg(conrelid::regclass || ' ' || conname, ', ') FROM pg_constraint WHERE NOT convalidated")"
  if [[ -n "$invalid" ]]; then echo "!! constraints no row was checked against: $invalid"; bad=1; else echo "== every constraint holds"; fi
  if in_server pg_amcheck -d "$copy" --heapallindexed --install-missing --no-dependent-toast >/dev/null 2>&1; then
    echo "== every page and index entry checks (pg_amcheck)"
  else
    echo "!! pg_amcheck found damage:"; in_server pg_amcheck -d "$copy" --heapallindexed --install-missing 2>&1 | head -40 | sed 's/^/   /'; bad=1
  fi
  return "$bad"
}

# A new database for <db>'s restored copy: the owner, the encoding and the locale of <db> itself.
create_like() {
  local db="$1" copy="$2" owner provider locale collate ctype clause
  IFS='|' read -r owner provider locale collate ctype <<< "$(pg -c "SELECT pg_get_userbyid(datdba), datlocprovider, coalesce(datlocale, ''), datcollate, datctype FROM pg_database WHERE datname = '$db'")"
  [[ -n "$owner" ]] || die "$server has no database $db"
  case "$provider" in
    i) clause="LOCALE_PROVIDER icu ICU_LOCALE '$locale'" ;;
    b) clause="LOCALE_PROVIDER builtin BUILTIN_LOCALE '$locale'" ;;
    *) clause="LOCALE_PROVIDER libc" ;;
  esac
  pg -c "CREATE DATABASE \"$copy\" OWNER \"$owner\" TEMPLATE template0 ENCODING 'UTF8' $clause LC_COLLATE '$collate' LC_CTYPE '$ctype'" >/dev/null
  pg -c "REVOKE ALL ON DATABASE \"$copy\" FROM PUBLIC" >/dev/null
  echo "$owner"
}

drop_verify() { verify_ok "$1"; pg -c "DROP DATABASE IF EXISTS \"$1\" WITH (FORCE)" >/dev/null; }

verify() {
  local db="$1"; db_ok "$db"; read_secrets "$2"
  local newest file
  newest="$(find "$root/dump" -maxdepth 1 -name "${db}_*_*.dump" -printf '%f\n' 2>/dev/null | grep -E "^${db}_(full|copy)_" | by_stamp | tail -1 || true)"
  local remote=""
  if [[ -n "$BACKUP_URL" ]] && { is_blob && [[ -n "$READ_SAS" ]] || ! is_blob; }; then
    remote="$(list_destination "$db/" | grep -E "(^|/)${db}_(full|copy)_[0-9]{8}T[0-9]{6}Z(_[a-z0-9-]+)?\.dump$" | by_stamp | tail -1 || true)"
  fi
  # the destination's newest, unless the box holds that one (or a newer one) itself
  if [[ -n "$remote" ]] && [[ -z "$newest" || "$(printf '%s\n%s\n' "$newest" "$(basename "$remote")" | by_stamp | tail -1)" != "$newest" ]]; then
    newest="$(basename "$remote")"; file="$root/restore/$newest"
    say "downloading $newest from $(describe)"
    install -d -o "$pg_uid" -g "$pg_uid" -m 750 "$root/restore"
    download "$remote" "$file"; chown "$pg_uid:$pg_uid" "$file"
  elif [[ -n "$newest" ]]; then
    file="$root/dump/$newest"; say "the newest dump is on the box: $newest"
  else
    die "there is no dump of $db, on the box or at the destination"
  fi
  local copy owner t0; copy="${db}_verify_$(date -u +%Y%m%d%H%M%S)"; verify_ok "$copy"
  trap 'drop_verify "'"$copy"'"; rm -f "'"$root/restore/$newest"'"' EXIT
  disk_guard $(( $(stat -c %s "$file") * 8 ))
  t0=$(date +%s)
  owner="$(create_like "$db" "$copy")"
  say "restoring $newest as $copy (owned by $owner)"
  in_server pg_restore --no-owner --role="$owner" --exit-on-error -d "$copy" "${file/#$root/$in}" \
    || { echo "!! $newest did not restore"; echo "The newest backup does NOT restore whole."; return 1; }
  echo "   restored in $(( $(date +%s) - t0 )) s"
  if check "$copy"; then echo "The newest backup restores whole."; else echo "The newest backup does NOT restore whole."; return 1; fi
}

drill() { local db; for db in $DATABASES; do (verify "$db" -) || echo "!! the weekly drill of $db failed" >&2; done; }

# ------------------------------------------------------------------------------------------ restore, to a moment; copies
# A database's WAL is the whole server's, so a moment is reached in a throwaway server: the newest base backup that ended
# before it, unpacked beside the backups, started from the server's own image with no network, replaying the archived WAL
# up to the moment. <db> is taken out of it (pg_dump | pg_restore) into a new database beside the app's, checked, and only
# then swapped in by name; the database it replaces is kept. Nothing is written over <db>.

has_db() { [[ "$(pg -c "SELECT count(*) FROM pg_database WHERE datname = '$1'")" == 1 ]]; }
room_for() {                                        # <bytes>: the server's databases live under docker's root
  local free; free=$(df --output=avail -B1 "$(docker info -f '{{.DockerRootDir}}')" | tail -1 | tr -d '[:space:]')
  (( free > $1 )) || die "only $((free / 1048576)) MB free for the server's databases, about $(($1 / 1048576)) MB wanted"
}
drop_named() { copy_ok "$1" "$2"; pg -c "DROP DATABASE IF EXISTS \"$2\" WITH (FORCE)" >/dev/null; }

# The newest base backup on the box that ended before <epoch> (base.json is written once it verified), or nothing.
base_before() {
  local dir best=""
  for dir in "$root"/base/*/; do
    dir="${dir%/}"
    [[ -f "$dir/base.json" && -f "$dir/base.tar.zst" ]] && (( $(stat -c %Y "$dir/base.json") < $1 )) && best="$dir"
  done
  echo "$best"
}

# The WAL written so far closed and archived, so a restore reaches the moment just past (archive_timeout is 15 minutes).
switch_wal() {
  local segment i; segment="$(pg -c "SELECT pg_walfile_name(pg_switch_wal())")"
  for i in $(seq 1 120); do
    [[ "$(pg -c "SELECT coalesce(last_archived_wal, '') >= '$segment' FROM pg_stat_archiver")" == t ]] && return 0
    sleep 1
  done
  die "$segment was not archived in 120 s (rask db backups --remote says why)"
}

# The grants and settings <from> has, given to <to>, so the database swapped in is reached as the one it replaces.
copy_grants() {
  local from="$1" to="$2"
  if [[ -z "$(pg -c "SELECT datacl FROM pg_database WHERE datname = '$from'")" ]]; then
    pg -c "GRANT CONNECT, TEMPORARY ON DATABASE \"$to\" TO PUBLIC" >/dev/null   # no grants: the default, PUBLIC connects
  else
    printf '%s\n' "SELECT format('GRANT %s ON DATABASE %I TO %s', a.privilege_type, '$to', CASE WHEN a.grantee = 0 THEN 'PUBLIC' ELSE quote_ident(pg_get_userbyid(a.grantee)) END)
      FROM pg_database d, aclexplode(d.datacl) a WHERE d.datname = '$from' \gexec" | pg >/dev/null
  fi
  printf '%s\n' "SELECT format('ALTER %s DATABASE %I SET %I = %s', CASE WHEN s.setrole = 0 THEN '' ELSE 'ROLE ' || quote_ident(pg_get_userbyid(s.setrole)) || ' IN' END, '$to',
      split_part(c, '=', 1), CASE WHEN split_part(c, '=', 1) IN ('search_path', 'temp_tablespaces', 'local_preload_libraries', 'session_preload_libraries')
        THEN substr(c, strpos(c, '=') + 1) ELSE quote_literal(substr(c, strpos(c, '=') + 1)) END)
    FROM pg_db_role_setting s JOIN pg_database d ON d.oid = s.setdatabase, unnest(s.setconfig) c WHERE d.datname = '$from' \gexec" | pg >/dev/null
}

# <copy> takes <db>'s name and <db> is kept as <before>: no one may connect to <db> meanwhile, its sessions are ended, and
# both renames are one transaction. False, with <db> as it was, when a session would not go.
swap() {
  local db="$1" copy="$2" before="$3" i
  pg -c "ALTER DATABASE \"$db\" ALLOW_CONNECTIONS false" >/dev/null
  for i in $(seq 1 30); do
    [[ "$(pg -c "SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE datname = '$db' AND pid <> pg_backend_pid()")" == 0 ]] && break
    sleep 1
  done
  if pg -c "BEGIN; ALTER DATABASE \"$db\" RENAME TO \"$before\"; ALTER DATABASE \"$copy\" RENAME TO \"$db\"; COMMIT;" >/dev/null; then
    pg -c "ALTER DATABASE \"$before\" ALLOW_CONNECTIONS true" >/dev/null
    return 0
  fi
  pg -c "ALTER DATABASE \"$db\" ALLOW_CONNECTIONS true" >/dev/null
  return 1
}

# The restore's throwaway server and its files go, and its copy unless it was swapped in (then that name is gone).
restore_cleanup() {
  if [[ -n "${pitr:-}" ]]; then docker rm -f -v "$pitr" >/dev/null 2>&1 || true; fi
  if [[ -n "${run:-}" ]]; then rm -rf "$run"; fi
  if [[ -n "${restored:-}" ]]; then drop_named "$restore_db" "$restored"; fi
}

restore() {
  restore_db="$1"; local db="$1" at="$2" mode="$3" now until base s stamp copy before
  db_ok "$db"; at_ok "$at"
  [[ "$mode" == plan || "$mode" == go ]] || die "a restore is plan or go"
  has_db "$db" || die "$server has no database $db"
  [[ "$(setting archive_mode)" == on ]] || die "$server does not archive its WAL, so there is no moment to restore to: rask db backup --remote --setup"
  now=$(date -u +%s); until=$((now + 1))
  if [[ "$at" != - ]]; then
    until=$(date -u -d "$at" +%s) || die "'$at' is no moment"
    (( until <= now )) || die "$at is ahead of the box's clock ($(date -u +%Y-%m-%dT%H:%M:%SZ))"
  fi
  base="$(base_before "$until")"
  [[ -n "$base" ]] || die "no base backup on the box ended before ${at/#-/now}: the box keeps $KEEP_DAYS days of its own; older ones are at $(describe)/postgres-$server/base/"
  s="$(basename "$base")"; stamp="$(date -u +%Y%m%d%H%M%S)"; copy="${db}_restore_$stamp"; before="${db}_before_$stamp"
  copy_ok "$db" "$copy"; copy_ok "$db" "$before"
  say "restore $db to ${at/#-/the newest archived moment}: the base backup $s (ended $(date -u -d "@$(stat -c %Y "$base/base.json")" +%Y-%m-%dT%H:%M:%SZ)), then the archived WAL on the box"
  say "restored beside $db as $copy, checked, then swapped in; $db is kept as $before"
  [[ "$mode" == go ]] || return 0

  exec 8>"/run/rask-pg-restore-$server.lock"; flock -n 8 || die "another restore on $server is running"
  local size all gid image owner had t0
  size="$(pg -c "SELECT pg_database_size('$db')")"; all="$(pg -c "SELECT sum(pg_database_size(datname)) FROM pg_database")"
  disk_guard $((all + size)); room_for $((size * 2))
  switch_wal
  gid="$(docker exec "$server" id -g postgres)"; image="$(docker inspect -f '{{.Image}}' "$server")"
  run="$root/restore/pitr-$stamp"; pitr="rask-pitr-$server-$stamp"
  trap restore_cleanup EXIT

  # Unpacked under the backups' lock, the WAL linked beside it: the schedule's prune cannot take either away meanwhile.
  lock
  install -d -o "$pg_uid" -g "$gid" -m 700 "$run" "$run/data" "$run/wal"
  [[ -z "$(find "$base" -maxdepth 1 -name '*.tar*' ! -name base.tar.zst ! -name '*.unsent')" ]] || die "$s holds tablespaces of their own, which a restore here does not handle"
  zstd -q -dc "$base/base.tar.zst" | tar -x -C "$run/data" || die "the base backup $s did not unpack"
  find "$root/wal" -maxdepth 1 -type f -regextype posix-extended -regex '.*/([0-9A-F]{24}|[0-9A-F]{8}\.history)' -exec cp -l -t "$run/wal" {} + 2>/dev/null \
    || find "$root/wal" -maxdepth 1 -type f -regextype posix-extended -regex '.*/([0-9A-F]{24}|[0-9A-F]{8}\.history)' -exec cp -t "$run/wal" {} +
  exec 9>&-
  touch "$run/data/recovery.signal"; chown -R "$pg_uid:$gid" "$run"; chmod 700 "$run/data"

  local target=()
  # the server's own spelling: recovery_target_time refuses ISO 8601's T and Z
  [[ "$at" == - ]] || target=(-c "recovery_target_time=$(date -u -d "$at" '+%Y-%m-%d %H:%M:%S+00')" -c recovery_target_action=promote)
  t0=$(date +%s)
  say "replaying the WAL in $pitr (no network, the image of $server)"
  docker run -d --name "$pitr" --network none --user "$pg_uid:$gid" -v "$run:/pitr" --entrypoint postgres "$image" -D /pitr/data \
    -c listen_addresses= -c unix_socket_directories=/pitr -c archive_mode=off -c hot_standby=off \
    -c "restore_command=cp /pitr/wal/%f %p" "${target[@]}" >/dev/null || die "could not start $pitr"
  until [[ "$(docker exec -u "$pg_uid" "$pitr" psql -h /pitr -U postgres -d postgres -X -At -c 'SELECT pg_is_in_recovery()' 2>/dev/null)" == f ]]; do
    if [[ "$(docker inspect -f '{{.State.Running}}' "$pitr" 2>/dev/null)" != true ]] || (( $(date +%s) - t0 > 3600 )); then
      echo "!! the WAL did not replay to ${at/#-/its end}:"; docker logs "$pitr" 2>&1 | tail -20 | sed 's/^/   /'; exit 1
    fi
    sleep 2
  done
  docker logs "$pitr" 2>&1 | grep -E 'recovery stopping|last completed transaction|redo done' | sed -E 's/^.*(LOG|FATAL): +/   /' || true
  echo "   replayed in $(( $(date +%s) - t0 )) s"
  [[ "$(docker exec -u "$pg_uid" "$pitr" psql -h /pitr -U postgres -d postgres -X -At -c "SELECT count(*) FROM pg_database WHERE datname = '$db'")" == 1 ]] \
    || { echo "!! $db did not exist at ${at/#-/that moment}"; exit 1; }

  restored="$copy"; owner="$(create_like "$db" "$copy")"
  say "taking $db out of it into $copy (owned by $owner)"
  docker exec -u "$pg_uid" "$pitr" pg_dump -h /pitr -U postgres -Fc -d "$db" \
    | docker exec -i -u postgres "$server" pg_restore --no-owner --role="$owner" --exit-on-error -d "$copy" \
    || { echo "!! $db did not restore into $copy"; exit 1; }
  docker rm -f -v "$pitr" >/dev/null; rm -rf "$run"
  had="$(pg -d "$copy" -c "SELECT count(*) FROM pg_extension WHERE extname = 'amcheck'")"
  check "$copy" || { echo "The restored database failed its check, so it was dropped and $db was left as it was."; exit 1; }
  (( had )) || pg -d "$copy" -c "DROP EXTENSION IF EXISTS amcheck" >/dev/null
  copy_grants "$db" "$copy"
  swap "$db" "$copy" "$before" || { echo "!! $db still had sessions after 30 s: nothing was swapped, $copy is dropped"; exit 1; }
  restored=""
  echo "Restored $db to ${at/#-/the newest archived moment}. The database it replaced is kept as $before; drop it when you no longer need it: sudo $installed $server drop-copy $db $before"
}

# A fresh copy of <db> beside it, for a deploy to rehearse its migrations on: its name alone on the last line.
copy() {
  local db="$1" name owner size; db_ok "$db"
  has_db "$db" || die "$server has no database $db"
  name="${db}_rehearsal_$(date -u +%Y%m%d%H%M%S)"; copy_ok "$db" "$name"
  size="$(pg -c "SELECT pg_database_size('$db')")"; room_for $((size * 3))
  owner="$(create_like "$db" "$name")"
  if ! docker exec -u postgres "$server" bash -o pipefail -c "pg_dump -Fc -d '$db' | pg_restore --no-owner --role='$owner' --exit-on-error -d '$name'" >&2; then
    drop_named "$db" "$name"; echo "the copy of $db did not restore (pg_dump | pg_restore): nothing is left" >&2; exit 1
  fi
  echo "$name"
}

drop_copy() { db_ok "$1"; drop_named "$1" "$2"; echo "Dropped $2."; }

main() {
  local step="${1:?step}"; shift
  [[ $EUID -eq 0 ]] || die "run as root (sudo): it reads $envfile and runs the server's tools"
  pg_uid="$(docker exec "$server" id -u postgres 2>/dev/null)" || die "no PostgreSQL container $server on this box"
  # the server writes base backups, dumps and its WAL here; the host compresses and sends from ship/ and restores from restore/
  [[ "$step" == doctor ]] || install -d -o "$pg_uid" -g "$pg_uid" -m 750 "$root" "$root/wal" "$root/base" "$root/dump" "$root/ship" "$root/ship/wal" "$root/restore"
  case "$step" in
    setup) setup "${1:?db}" "${2:?yes|no}" "${3:?file|-}" ;;
    doctor) doctor ;;
    base) base ;;
    dump) dump "${1:?db}" "${2:?full|copy}" "${3:?label|-}" ;;
    dump-all) dump_all ;;
    ship) ship ;;
    list) list "${1:?db}" "${2:?file|-}" ;;
    verify) verify "${1:?db}" "${2:?file|-}" ;;
    drill) drill ;;
    restore) restore "${1:?db}" "${2:?at|-}" "${3:?plan|go}" ;;
    copy) copy "${1:?db}" ;;
    drop-copy) drop_copy "${1:?db}" "${2:?name}" ;;
    *) die "unknown step '$step'" ;;
  esac
}

main "$@" < /dev/null
