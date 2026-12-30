# shellcheck disable=SC2154 # the settings (db, home, server, ...) are assigned above this text by the CLI
# `rask db rehearse`'s box side (src/Rask.Cli/Rehearsal/rehearse.sh): a release's migrations rehearsed IN FULL on a fresh
# copy of production, on the box, before they may reach production. The CLI runs it as root, one step at a time:
#
#   ssh deploy@box sudo bash -c '<settings + this script>' rehearse <step> <copy> [args]
#
#   pending <ids...>          the migrations production's history lacks, one a line (reads $db's history, nothing else)
#   restore <copy>            a fresh COPY_ONLY backup of $db restored as <copy>, the backup file removed after; every
#                             unprocessed outbox message production had queued is held in the copy, so none runs there
#   snapshot <copy> <name>    every table's exact row count, the history, the newest row's moment and every check
#   start <copy> <image>      the built image started against <copy>: it applies its own migrations as it starts, as in
#                             production; waits for /version, prints the whole log
#   verify <copy> <ids...>    read-only checks: history, Rask's key types, no rebuild left, the outbox's follow-ups
#                             drained, counts and checks against "before", the newest row's moment
#   again <copy> <ids...>     the data steps <ids> run a second time (history rows out, the app restarted): every count
#                             and check must stay what "after" holds
#   query <copy>              /version, /login and one real API call through the app, with a key minted IN THE COPY
#   cleanup <copy> <image>    the container, the image, <copy>, the backup files and the snapshots: always
#
# The copy is named <db>_rehearsal_<run>_<attempt>; any other name is refused, so no step can name production. The only
# things done to production are a COPY_ONLY backup and `pending`'s read of its history. What leaves the box is results -
# counts, types, minutes, HTTP statuses - never a row.
#
# The settings (db, home, server, ...) are assigned above this text by the CLI, every value single-quoted.
set -euo pipefail

die() { echo "rehearse: $*" >&2; exit 2; }

prefix="${db//_/-}"                             # tracker -> tracker-rehearsal-<run>-<attempt>, tracker-rehearsal:<run>-<attempt>

copy_ok() { [[ "$1" =~ ^${db}_rehearsal_[0-9]{1,20}_[0-9]{1,4}$ ]] || die "'$1' is no rehearsal copy's name: refused"; }
image_ok() { [[ "$1" =~ ^${prefix}-rehearsal:[a-z0-9_-]+$ ]]; }
ids_ok() { local id; for id in "$@"; do [[ "$id" =~ ^[0-9]{14}_[A-Za-z0-9_]+$ ]] || die "'$id' is no migration id"; done; }

# sqlcmd as sa inside the database server's container; the password in the environment, never on a command line.
sa() {
  local pw; pw="$(sed -n 's/^MSSQL_SA_PASSWORD=//p' "$home/sa.env")"
  docker exec -e SQLCMDPASSWORD="$pw" "$server" /opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa -h -1 -W "$@"
}

work() { echo "$home/backup/rehearsal/$1"; }    # inside the server: /var/opt/mssql/backup/rehearsal/<copy>
# The snapshots and the run's key, root only, on the host: one directory per server AND copy, since two SQL Server
# containers on one host may each hold a database of the app's name (and the same rehearsal's copy name) - shared, one
# run's "before" would be read against the other's "after", and one run's cleanup would delete the other's snapshots.
state() { echo "/var/tmp/$prefix-rehearsal/$server-$1"; }
container() { echo "${1//_/-}"; }
id_values() { local v; v=$(printf "(N'%s')," "$@"); echo "${v%,}"; }

pending() {
  ids_ok "$@"
  (( $# )) || return 0
  sa -d "$db" -Q "SET NOCOUNT ON; SELECT v.Id FROM (VALUES $(id_values "$@")) AS v(Id) WHERE NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h WHERE h.MigrationId = v.Id) ORDER BY v.Id"
}

# What an earlier rehearsal left behind when its runner died before its cleanup: one rehearsal runs at a time (the
# workflow's concurrency group), so every other rehearsal copy and container is stale.
sweep() {
  local copy="$1" old
  for old in $(sa -Q "SET NOCOUNT ON; SELECT name FROM sys.databases WHERE name LIKE N'${db//_/[_]}[_]rehearsal[_]%' AND name <> N'$copy'"); do
    copy_ok "$old"; echo "== a stale rehearsal copy dropped first: $old"; cleanup "$old" none >/dev/null
  done
  # awk, not grep: a grep that finds none fails, and pipefail would take that for an error
  docker ps -a --format '{{.Names}}' | awk -v me="$(container "$copy")" -v re="^${prefix}-rehearsal-[0-9]+-[0-9]+\$" '$0 ~ re && $0 != me' | xargs -r docker rm -f >/dev/null
}

restore() {
  local copy="$1" dir; dir="$(work "$copy")"
  sweep "$copy"
  install -d -m 750 -o 10001 -g 10001 "$home/backup/rehearsal" "$dir"
  install -d -m 700 "$(state "$copy")"
  local size free
  size=$(sa -Q "SET NOCOUNT ON; SELECT CAST(SUM(CAST(size AS bigint)) * 8192 AS bigint) FROM sys.master_files WHERE database_id = DB_ID(N'$db')" | tr -d '[:space:]')
  free=$(df --output=avail -B1 "$home/backup" | tail -1 | tr -d '[:space:]')
  (( free > size * 3 )) || die "only $((free / 1048576)) MB free, about $((size * 3 / 1048576)) MB wanted (backup + copy)"
  local file="/var/opt/mssql/backup/rehearsal/$copy/$db.bak" t0
  t0=$(date +%s)
  echo "== COPY_ONLY backup of $db ($((size / 1048576)) MB of files): reads production, changes nothing in it"
  sa -Q "BACKUP DATABASE [$db] TO DISK = N'$file' WITH COPY_ONLY, CHECKSUM, INIT" >/dev/null
  echo "   backed up in $(( $(date +%s) - t0 )) s"
  # The backup's logical files moved to files of the copy's name (RESTORE FILELISTONLY: LogicalName 1st, Type 3rd, FileId 7th).
  local moves
  moves="$(sa -s '|' -Q "RESTORE FILELISTONLY FROM DISK = N'$file'" | awk -F'|' -v c="$copy" '
    NF >= 7 && ($3 == "D" || $3 == "L") { printf "%sMOVE N'\''%s'\'' TO N'\''/var/opt/mssql/data/%s_%s%s'\''", sep, $1, c, $7, ($3 == "L" ? ".ldf" : ".mdf"); sep = ", " }')"
  [[ -n "$moves" ]] || die "RESTORE FILELISTONLY gave no files"
  [[ "$moves" != *"/data/$db."* && "$moves" != *"/data/${db}_log."* ]] || die "a MOVE would land on production's files"
  t0=$(date +%s)
  echo "== RESTORE as [$copy] (new files; [$db] is not named)"
  sa -Q "RESTORE DATABASE [$copy] FROM DISK = N'$file' WITH $moves, CHECKSUM, RECOVERY" >/dev/null
  rm -f "$dir/$db.bak"
  # The app's own login, as production has it: db_owner (its migrations change the schema). Simple recovery: no log to keep.
  local login; login="$(sed -nE 's/.*User ID=([^;]*).*/\1/p' "$home/connection-string")"
  [[ "$login" =~ ^[a-z][a-z0-9_]{0,30}$ ]] || die "no app login in $home/connection-string"
  sa -Q "ALTER DATABASE [$copy] SET RECOVERY SIMPLE" >/dev/null
  sa -d "$copy" -Q "IF USER_ID(N'$login') IS NULL CREATE USER [$login] FOR LOGIN [$login] ELSE ALTER USER [$login] WITH LOGIN = [$login]; ALTER ROLE db_owner ADD MEMBER [$login];" >/dev/null
  echo "   restored in $(( $(date +%s) - t0 )) s, backup file removed: $(sa -d "$copy" -Q "SET NOCOUNT ON; SELECT CONCAT(COUNT(*), ' tables') FROM sys.tables")"
  # The durable messages production had not run yet are held IN THE COPY (leased far ahead), so the app started on it
  # runs none of them: production runs them itself. What the migrations' data steps enqueue is not held (verify waits).
  local held; held="$(sa -d "$copy" -Q "SET NOCOUNT ON; IF OBJECT_ID(N'dbo.OutboxMessage') IS NOT NULL BEGIN UPDATE dbo.OutboxMessage SET ClaimedUntil = '9999-12-31', ClaimToken = NEWID() WHERE ProcessedAt IS NULL; SELECT @@ROWCOUNT; END ELSE SELECT 0" | tr -d '[:space:]')"
  echo "   $held unprocessed outbox messages held in the copy: none will run"
}

snapshot() {
  local copy="$1" name="$2" dir i; dir="$(state "$copy")"
  [[ "$name" =~ ^[a-z]+$ ]] || die "'$name' is no snapshot name"
  # every table's exact count (COUNT_BIG, not the partitions' estimate)
  sa -d "$copy" -Q "SET NOCOUNT ON; DECLARE @q nvarchar(max) = (SELECT STRING_AGG(CAST(N'SELECT N''' + REPLACE(s.name + N'.' + t.name, N'''', N'''''') + N'|'' + CAST(COUNT_BIG(*) AS nvarchar(20)) FROM ' + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) AS nvarchar(max)), N' UNION ALL ') FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE t.is_ms_shipped = 0); SET @q = N'SELECT x FROM (' + @q + N') v(x) ORDER BY x'; EXEC (@q);" | LC_ALL=C sort -t"|" -k1,1 > "$dir/$name.counts"
  # the migrations applied by then
  sa -d "$copy" -Q "SET NOCOUNT ON; SELECT MigrationId FROM dbo.__EFMigrationsHistory" | tr -d '[:blank:]\r' | sed '/^$/d' > "$dir/$name.history"
  # the newest row's moment as stored, among those not dated past tomorrow (a wrong clock may have left some far ahead,
  # counted apart): no migration may move it
  if [[ -n "$newest_table" ]]; then
    sa -d "$copy" -Q "SET NOCOUNT ON; SELECT CONVERT(varchar(27), MAX([$newest_column]), 126) FROM $newest_table WHERE [$newest_column] < DATEADD(day, 1, SYSUTCDATETIME())" | tr -d '[:space:]' > "$dir/$name.newest"
    sa -d "$copy" -Q "SET NOCOUNT ON; SELECT COUNT_BIG(*) FROM $newest_table WHERE [$newest_column] >= DATEADD(day, 1, SYSUTCDATETIME())" | tr -d '[:space:]' > "$dir/$name.future"
  fi
  # the app's own checks (.rask/rehearsal/checks/*.sql): what each answers, kept on the box
  for i in "${!check_names[@]}"; do
    sa -x -d "$copy" -Q "SET NOCOUNT ON; $(base64 -d <<< "${check_sql[$i]}")" | tr -d '[:blank:]\r' | sed '/^$/d' | LC_ALL=C sort > "$dir/$name.check.${check_names[$i]}"
  done
  echo "== snapshot $name: $(wc -l < "$dir/$name.counts") tables, $(awk -F'|' '{ s += $2 } END { print s }' "$dir/$name.counts") rows"
}

# The connection string the app has in production, pointed at the copy.
copy_cs() { sed -E "s/(^|;)Database=[^;]*/\1Database=$1/" "$home/connection-string" | tr -d '\n'; }

# Waits (30 minutes: a migration command may take 20) for the container's /version to name the rehearsal.
wait_up() {
  local name="$1" began ip answer; began=$(date +%s)
  while (( $(date +%s) - began < 1800 )); do
    [[ "$(docker inspect -f '{{.State.Running}}' "$name" 2>/dev/null)" == true ]] || return 1
    ip="$(docker inspect -f "{{(index .NetworkSettings.Networks \"$network\").IPAddress}}" "$name")"
    if [[ -n "$ip" ]] && answer="$(curl -s -m 5 "http://$ip:$port/version")" && [[ "$answer" == *rehearsal-* ]]; then
      echo "$answer"; return 0
    fi
    sleep 3
  done
  return 1
}

start() {
  local copy="$1" image="$2" name dir; name="$(container "$copy")"; dir="$(state "$copy")"
  image_ok "$image" || die "'$image' is no rehearsal image"
  docker rm -f "$name" >/dev/null 2>&1 || true
  # As the deploy starts it, but at the copy: the app's rehearsal settings (no printer, no outside service), its own log
  # store in the container, a version that names it, and - when the app signs its tokens - the run's own key.
  ( umask 077
    printf 'Rask__ConnectionStrings__App=%s\n' "$(copy_cs "$copy")" > "$dir/env"
    if [[ -n "$key_env" ]]; then openssl rand -hex 32 > "$dir/signing.key"; printf '%s=%s\n' "$key_env" "$(cat "$dir/signing.key")" >> "$dir/env"; fi
    [[ -z "$env_lines" ]] || printf '%s\n' "$env_lines" >> "$dir/env"
    printf 'Rask__Version=rehearsal-%s\nRask__ConnectionStrings__Logs=Data Source=/tmp/logs.db\n' "$copy" >> "$dir/env" )
  docker run -d --name "$name" --network "$network" --memory "$memory" --cpus "$cpus" --env-file "$dir/env" "$image" >/dev/null
  rm -f "$dir/env"
  local began answer up=0; began=$(date +%s)
  echo "== $name started at $(date -u +%H:%M:%SZ): applying its migrations to [$copy]"
  answer="$(wait_up "$name")" && up=1
  local took=$(( $(date +%s) - began ))
  echo "== the app's log"
  docker logs -t "$name" 2>&1 | sed 's/^/   /'
  if (( up )); then
    echo "== /version answered $answer, $took s after the start (migrations + start)"
  else
    echo "== the app did not come up in $took s: $(docker inspect -f 'running={{.State.Running}} exit={{.State.ExitCode}}' "$name")"
    return 1
  fi
}

# One check's answer, before -> after (or after -> again): same, same or <value>, or shown only.
compare_check() {
  local dir="$1" from="$2" to="$3" i="$4" cname rule was is
  cname="${check_names[$i]}"; rule="${check_rule[$i]}"
  was="$dir/$from.check.$cname"; is="$dir/$to.check.$cname"
  local shown; if (( $(wc -l < "$is") <= 1 )); then shown="$(cat "$was") -> $(cat "$is")"; else shown="$(wc -l < "$is") lines"; fi
  if cmp -s "$was" "$is"; then echo "   $cname unchanged ($shown)"; return 0; fi
  if [[ "$rule" == show && "$from" == before ]]; then echo "   $cname: $shown"; return 0; fi
  if [[ "$rule" == "same or "* && "$(cat "$is")" == "${rule#same or }" ]]; then echo "   $cname: $shown (as wanted)"; return 0; fi
  echo "!! $cname changed: $shown, $(LC_ALL=C comm -13 "$was" "$is" | wc -l) lines new, $(LC_ALL=C comm -23 "$was" "$is" | wc -l) gone"
  return 1
}

# Every table's count, <from> -> <to>: the host's own tables may move, and the ones a pending migration declares (even
# dropped: a migration that drops a table with rows declares it); an empty table may be dropped, a new one may come empty.
compare_counts() {
  local dir="$1" from="$2" to="$3" bad=0 changed table was is
  changed="$(LC_ALL=C join -t'|' -a1 -a2 -e missing -o 0,1.2,2.2 "$dir/$from.counts" "$dir/$to.counts" | awk -F'|' '$2 != $3')"
  if [[ -z "$changed" ]]; then echo "   every table unchanged ($(wc -l < "$dir/$to.counts") tables)"; return 0; fi
  while IFS='|' read -r table was is; do
    if [[ "$table" =~ ^($moving)$ ]]; then echo "   $table $was -> $is (the host's own)"
    elif [[ " ${declared[*]} " == *" $table "* ]]; then echo "   $table $was -> $is (declared by a migration)"
    elif [[ "$was" == 0 && "$is" == missing ]]; then echo "   $table empty -> dropped"
    elif [[ "$was" == missing && "$is" == 0 ]]; then echo "   $table new, empty"
    else echo "!! $table $was -> $is"; bad=1; fi
  done <<< "$changed"
  return "$bad"
}

verify() {
  local copy="$1"; shift
  ids_ok "$@"
  local dir bad=0 i; dir="$(state "$copy")"
  echo "== migrations in [$copy]'s history"
  local missing=""
  (( $# )) && missing="$(sa -d "$copy" -Q "SET NOCOUNT ON; SELECT v.Id FROM (VALUES $(id_values "$@")) AS v(Id) WHERE NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory h WHERE h.MigrationId = v.Id)")"
  if [[ -n "$missing" ]]; then echo "!! not applied: $missing"; bad=1; else echo "   all $# applied"; fi

  echo "== Rask's key types"
  sa -d "$copy" -Q "SET NOCOUNT ON; SELECT CONCAT(t.name, '.', c.name, ' ', ty.name) FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id JOIN sys.types ty ON ty.user_type_id = c.user_type_id WHERE t.name IN (N'Job', N'OutboxMessage', N'RecurringJobState') AND c.name IN (N'Id', N'TenantId', N'UserId', N'ClaimToken', N'Batch') ORDER BY 1" | sed 's/^/   /'
  local wrong; wrong="$(sa -d "$copy" -Q "SET NOCOUNT ON; SELECT CONCAT(t.name, '.Id is ', ty.name) FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id JOIN sys.types ty ON ty.user_type_id = c.user_type_id WHERE t.name IN (N'Job', N'OutboxMessage') AND c.name = N'Id' AND ty.name <> N'uniqueidentifier'")"
  [[ -z "$wrong" ]] || { echo "!! $wrong"; bad=1; }

  echo "== tables a rebuild left behind"
  local left; left="$(sa -d "$copy" -Q "SET NOCOUNT ON; SELECT name FROM sys.tables WHERE name LIKE N'%rask[_]rebuild%'")"
  if [[ -n "$left" ]]; then echo "!! left behind: $left"; bad=1; else echo "   none"; fi

  # what the data steps' saves left the outbox to do - the handlers the app names - done before the copy is read
  if (( ${#await_outbox[@]} )); then
    local like="" pattern waited=0
    for pattern in "${await_outbox[@]}"; do like+="${like:+ OR }Handler LIKE N'${pattern//\'/\'\'}'"; done
    while (( waited < 900 )) && [[ "$(sa -d "$copy" -Q "SET NOCOUNT ON; SELECT COUNT_BIG(*) FROM dbo.OutboxMessage WHERE ProcessedAt IS NULL AND (ClaimedUntil IS NULL OR ClaimedUntil < '9999-01-01') AND ($like)" | tr -d '[:space:]')" != 0 ]]; do
      sleep 10; waited=$(( waited + 10 ))
    done
    echo "== the outbox's follow-ups ($like) done, waited $waited s"
  fi

  echo "== row counts, before the migration -> after it"
  snapshot "$copy" after >/dev/null
  compare_counts "$dir" before after || bad=1

  if (( ${#check_names[@]} )); then
    echo "== the app's checks, before -> after"
    for i in "${!check_names[@]}"; do compare_check "$dir" before after "$i" || bad=1; done
  fi

  if [[ -n "$newest_table" ]]; then
    echo "== the newest row's moment ($newest_table.$newest_column)"
    local was is; was="$(cat "$dir/before.newest")"; is="$(cat "$dir/after.newest")"
    if [[ -z "$was" || -z "$is" ]]; then
      echo "!! no row read (before '${was:+set}', after '${is:+set}')"; bad=1
    else
      # stored as the wall clock of $newest_zone (or UTC): no migration moves it, and it is not ahead of that clock now
      local now="SYSUTCDATETIME()"
      [[ -z "$newest_zone" ]] || now="CAST(SYSUTCDATETIME() AT TIME ZONE 'UTC' AT TIME ZONE N'$newest_zone' AS datetime2)"
      local line moved behind
      line="$(sa -d "$copy" -Q "SET NOCOUNT ON; DECLARE @was datetime2 = '$was', @is datetime2 = '$is'; SELECT CONCAT(DATEDIFF(minute, @was, @is), '|', DATEDIFF(minute, @is, $now))")"
      IFS='|' read -r moved behind <<< "$(tr -d '[:space:]' <<< "$line")"
      echo "   moved $moved min (expected 0), now $behind min before the clock; dated past tomorrow: $(cat "$dir/before.future") before, $(cat "$dir/after.future") after"
      (( moved == 0 )) || { echo "!! moved $moved min, not 0"; bad=1; }
      (( behind >= -5 )) || { echo "!! the newest row is $(( -behind )) min ahead of the clock now"; bad=1; }
    fi
  fi
  return "$bad"
}

again() {
  local copy="$1"; shift
  ids_ok "$@"
  (( $# )) || { echo "== no data step of this release runs again"; return 0; }
  local dir name id i; dir="$(state "$copy")"; name="$(container "$copy")"
  for id in "$@"; do
    echo "== $id run again: its history rows taken out, the app restarted"
    sa -d "$copy" -Q "SET NOCOUNT ON; DELETE FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'$id'; IF OBJECT_ID(N'dbo.__RaskDataSteps') IS NOT NULL DELETE FROM dbo.__RaskDataSteps WHERE MigrationId = N'$id';" >/dev/null
  done
  local since; since="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  docker restart "$name" >/dev/null
  local up=0; wait_up "$name" >/dev/null && up=1
  docker logs --since "$since" "$name" 2>&1 | grep -iE 'warn|fail|exception' | sed -n '1,40s/^/   /p' || true
  (( up )) || { echo "!! the app did not come up again"; return 1; }
  local bad=0
  snapshot "$copy" again >/dev/null
  echo "== row counts, after -> again"
  compare_counts "$dir" after again || bad=1
  for i in "${!check_names[@]}"; do compare_check "$dir" after again "$i" || bad=1; done
  return "$bad"
}

b64url() { openssl base64 -A | tr '+/' '-_' | tr -d '='; }

query() {
  local copy="$1" name dir; name="$(container "$copy")"; dir="$(state "$copy")"
  local ip; ip="$(docker inspect -f "{{(index .NetworkSettings.Networks \"$network\").IPAddress}}" "$name")"
  echo "== /version: $(curl -s -m 10 -o /dev/null -w '%{http_code}' "http://$ip:$port/version")"
  echo "== /login: $(curl -s -m 30 -o /dev/null -w '%{http_code}' "http://$ip:$port/login")"
  [[ -n "$query_path" ]] || return 0
  local sql result="" token="" secret hash
  sql="$(base64 -d <<< "$query_sql")"
  case "$query_token" in
    key)
      # a key minted IN THE COPY: the app keeps its hash (the query's $(TokenHash)), the copy is thrown away after
      secret="${query_prefix}$(openssl rand -hex 32)"; hash="$(printf '%s' "$secret" | sha256sum | cut -c1-64)"
      result="$(sa -d "$copy" -v "TokenHash=$hash" -Q "SET NOCOUNT ON; SET XACT_ABORT ON; $sql" | tr -d '[:space:]')"
      token="$secret" ;;
    jwt)
      # the query answers the token's claims; signed with the run's own key, which only this container accepts
      [[ -s "$dir/signing.key" ]] || die "a jwt query needs the run's key (rehearsal.signingKeyEnv)"
      local claims now header payload signature
      claims="$(sa -d "$copy" -Q "SET NOCOUNT ON; $sql" | tr -d '\r' | sed '/^$/d' | head -1)"
      [[ "$claims" == "{"*"}" ]] || { echo "!! the query gave no claims"; return 1; }
      now=$(date +%s)
      header="$(printf '%s' '{"alg":"HS256","typ":"JWT"}' | b64url)"
      payload="$(printf '%s,"iat":%s,"nbf":%s,"exp":%s}' "${claims%\}}" "$((now - 60))" "$((now - 60))" "$((now + 600))" | b64url)"
      signature="$(printf '%s.%s' "$header" "$payload" | openssl dgst -sha256 -mac HMAC -macopt "key:$(cat "$dir/signing.key")" -binary | b64url)"
      token="$header.$payload.$signature" ;;
    *)
      [[ -z "$sql" ]] || result="$(sa -d "$copy" -Q "SET NOCOUNT ON; $sql" | tr -d '[:space:]')" ;;
  esac
  [[ "$result" =~ ^[A-Za-z0-9._~-]*$ ]] || { echo "!! the query's answer is no URL value"; return 1; }
  [[ "$query_path" != *"{result}"* || -n "$result" ]] || { echo "!! the query found nothing to ask for"; return 1; }
  local path="$query_path" from to code bytes
  from="$(date -u -d '-31 days' +%F)"; to="$(date -u -d '+1 day' +%F)"
  path="${path//\{result\}/$result}"; path="${path//\{from\}/$from}"; path="${path//\{to\}/$to}"
  local -a auth=(); [[ -z "$token" ]] || auth=(-H "Authorization: Bearer $token")
  code="$(curl -s -m 120 -o "$dir/answer" -w '%{http_code}' "${auth[@]}" "http://$ip:$port$path")" || true
  bytes="$(wc -c < "$dir/answer" 2>/dev/null | tr -d '[:space:]')"
  rm -f "$dir/answer"
  echo "== GET ${query_path%%\?*}: HTTP $code, ${bytes:-0} bytes"
  [[ " $query_expect " == *" $code "* ]] || { echo "!! the query answered $code (wanted $query_expect)"; docker logs --since 3m "$name" 2>&1 | grep -iE 'fail|exception|error' -A20 | head -60 | sed 's/^/   /'; return 1; }
}

cleanup() {
  local copy="$1" image="$2"
  docker rm -f "$(container "$copy")" >/dev/null 2>&1 && echo "== container removed" || true
  image_ok "$image" && docker rmi -f "$image" >/dev/null 2>&1 && echo "== image removed" || true
  sa -Q "IF DB_ID(N'$copy') IS NOT NULL BEGIN ALTER DATABASE [$copy] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$copy]; END" >/dev/null
  echo "== [$copy] dropped: $(sa -Q "SET NOCOUNT ON; SELECT CASE WHEN DB_ID(N'$copy') IS NULL THEN 'gone' ELSE 'STILL THERE' END" | tr -d '[:space:]')"
  rm -rf "$(work "$copy")" "$(state "$copy")"
  echo "== backup files, snapshots and the run's key removed"
}

main() {
  local step="${1:?step}"; shift
  [[ $EUID -eq 0 ]] || die "run as root (sudo): it reads $home"
  case "$step" in
    pending) pending "$@" ;;
    restore) copy_ok "${1:?copy}"; restore "$1" ;;
    snapshot) copy_ok "${1:?copy}"; snapshot "$1" "${2:?name}" ;;
    start) copy_ok "${1:?copy}"; start "$1" "${2:?image}" ;;
    verify) copy_ok "${1:?copy}"; local copy="$1"; shift; verify "$copy" "$@" ;;
    again) copy_ok "${1:?copy}"; local copy="$1"; shift; again "$copy" "$@" ;;
    query) copy_ok "${1:?copy}"; query "$1" ;;
    cleanup) copy_ok "${1:?copy}"; cleanup "$1" "${2:?image}" ;;
    *) die "unknown step '$step'" ;;
  esac
}

main "$@" < /dev/null
