# shellcheck disable=SC2154 # the settings (db, home, server, ...) are assigned above this text by the CLI
# `rask db rehearse`'s box side on PostgreSQL (src/Rask.Cli/Rehearsal/rehearse-postgres.sh): rehearse.sh's steps, the
# same names, arguments and report, with PostgreSQL's own SQL and tools - run inside the server's container (docker exec,
# psql over its socket as postgres), so no password is read and the tools are the server's version. The CLI runs it as
# root, one step at a time:
#
#   ssh deploy@box sudo bash -c '<settings + this script>' rehearse <step> <copy> [args]
#
#   pending <ids...>          the migrations production's history lacks, one a line (reads $db's history, nothing else)
#   restore <copy>            a fresh pg_dump of $db restored as <copy> (its owner, encoding and locale; every object the
#                             app's role's), piped - no file left; every unprocessed outbox message production had queued
#                             is held in the copy, so none runs there
#   snapshot <copy> <name>    every table's exact row count, the history, the newest row's moment and every check
#   start <copy> <image>      the built image started against <copy>: it applies its own migrations as it starts, as in
#                             production; waits for /version, prints the whole log
#   verify <copy> <ids...>    read-only checks: history, Rask's key types, no rebuild left, the outbox's follow-ups
#                             drained, counts and checks against "before", the newest row's moment
#   again <copy> <ids...>     the data steps <ids> run a second time (history rows out, the app restarted): every count
#                             and check must stay what "after" holds
#   query <copy>              /version, /login and one real API call through the app, with a key minted IN THE COPY
#   cleanup <copy> <image>    the container, the image, <copy> and the snapshots: always
#
# The copy is named <db>_rehearsal_<run>_<attempt>; any other name is refused, so no step can name production. The only
# things done to production are pg_dump's read (a snapshot: it changes nothing and blocks no write) and `pending`'s read of
# its history. What leaves the box is results - counts, types, minutes, HTTP statuses - never a row.
#
# The app's checks and query are PostgreSQL SQL; the query's bearer hash is psql's :'TokenHash'.
set -euo pipefail

die() { echo "rehearse: $*" >&2; exit 2; }

prefix="${db//_/-}"                             # tracker -> tracker-rehearsal-<run>-<attempt>, tracker-rehearsal:<run>-<attempt>

copy_ok() { [[ "$1" =~ ^${db}_rehearsal_[0-9]{1,20}_[0-9]{1,4}$ ]] || die "'$1' is no rehearsal copy's name: refused"; }
image_ok() { [[ "$1" =~ ^${prefix}-rehearsal:[a-z0-9_-]+$ ]]; }
ids_ok() { local id; for id in "$@"; do [[ "$id" =~ ^[0-9]{14}_[A-Za-z0-9_]+$ ]] || die "'$id' is no migration id"; done; }

# psql as postgres over the server's own socket, inside its container: no password anywhere. SQL on stdin when given none.
pg() { docker exec -i -u postgres "$server" psql -X -q -At -v ON_ERROR_STOP=1 "$@"; }

# The snapshots and the run's key, root only, on the host: one directory per server AND copy, since two PostgreSQL servers
# on one host may each hold a database of the app's name (and the same rehearsal's copy name) - shared, one run's
# "before" would be read against the other's "after", and one run's cleanup would delete the other's snapshots.
state() { echo "/var/tmp/$prefix-rehearsal/$server-$1"; }
container() { echo "${1//_/-}"; }
id_values() { local v; v=$(printf "('%s')," "$@"); echo "${v%,}"; }

history='"__EFMigrationsHistory"'

pending() {
  ids_ok "$@"
  (( $# )) || return 0
  pg -d "$db" -c "SELECT v.id FROM (VALUES $(id_values "$@")) AS v(id) WHERE NOT EXISTS (SELECT 1 FROM $history h WHERE h.\"MigrationId\" = v.id) ORDER BY v.id"
}

# What an earlier rehearsal left behind when its runner died before its cleanup: one rehearsal runs at a time (the
# workflow's concurrency group), so every other rehearsal copy and container is stale.
sweep() {
  local copy="$1" old
  for old in $(pg -c "SELECT datname FROM pg_database WHERE datname ~ '^${db}_rehearsal_[0-9]+_[0-9]+\$' AND datname <> '$copy'"); do
    copy_ok "$old"; echo "== a stale rehearsal copy dropped first: $old"; cleanup "$old" none >/dev/null
  done
  # awk, not grep: a grep that finds none fails, and pipefail would take that for an error
  docker ps -a --format '{{.Names}}' | awk -v me="$(container "$copy")" -v re="^${prefix}-rehearsal-[0-9]+-[0-9]+\$" '$0 ~ re && $0 != me' | xargs -r docker rm -f >/dev/null
}

# A table and its column under Rask's own names or the ones an app kept: the first of the names that exists, or empty.
table_of() { local t; for t in "$@"; do [[ -n "$(pg -d "$copy_db" -c "SELECT to_regclass('public.\"$t\"')")" ]] && { echo "\"$t\""; return; }; done; echo ""; }
column_of() {
  local table="$1" c; shift
  for c in "$@"; do
    [[ "$(pg -d "$copy_db" -c "SELECT count(*) FROM pg_attribute WHERE attrelid = to_regclass('public.$table') AND attname = '$c' AND NOT attisdropped")" == 1 ]] && { echo "\"$c\""; return; }
  done
  echo ""
}

restore() {
  local copy="$1" owner provider locale collate ctype clause size free
  sweep "$copy"
  install -d -m 700 "$(state "$copy")"
  IFS='|' read -r owner provider locale collate ctype <<< "$(pg -c "SELECT pg_get_userbyid(datdba), datlocprovider, coalesce(datlocale, ''), datcollate, datctype FROM pg_database WHERE datname = '$db'")"
  [[ -n "$owner" ]] || die "$server has no database $db"
  size=$(pg -c "SELECT pg_database_size('$db')")
  free=$(df --output=avail -B1 "$(docker info -f '{{.DockerRootDir}}')" | tail -1 | tr -d '[:space:]')
  (( free > size * 3 )) || die "only $((free / 1048576)) MB free, about $((size * 3 / 1048576)) MB wanted (the copy and its indexes)"
  case "$provider" in
    i) clause="LOCALE_PROVIDER icu ICU_LOCALE '$locale'" ;;
    b) clause="LOCALE_PROVIDER builtin BUILTIN_LOCALE '$locale'" ;;
    *) clause="LOCALE_PROVIDER libc" ;;
  esac
  pg -c "CREATE DATABASE \"$copy\" OWNER \"$owner\" TEMPLATE template0 ENCODING 'UTF8' $clause LC_COLLATE '$collate' LC_CTYPE '$ctype'" >/dev/null
  # when it was made, for `rask ci sweep`: PostgreSQL keeps no creation time of a database
  pg -c "COMMENT ON DATABASE \"$copy\" IS 'rask rehearsal $(date +%s)'" >/dev/null
  pg -c "REVOKE ALL ON DATABASE \"$copy\" FROM PUBLIC" >/dev/null
  local t0; t0=$(date +%s)
  echo "== pg_dump of $db ($((size / 1048576)) MB) into [$copy]: reads production in one snapshot, changes nothing in it"
  docker exec -u postgres "$server" bash -o pipefail -c "pg_dump -Fc -d '$db' | pg_restore --no-owner --role='$owner' --exit-on-error -d '$copy'" \
    || die "the copy did not restore (pg_dump | pg_restore)"
  echo "   restored in $(( $(date +%s) - t0 )) s, owned by $owner: $(pg -d "$copy" -c "SELECT count(*) || ' tables' FROM pg_tables WHERE schemaname NOT IN ('pg_catalog', 'information_schema')")"
  # The durable messages production had not run yet are held IN THE COPY (leased far ahead), so the app started on it
  # runs none of them: production runs them itself. What the migrations' data steps enqueue is not held (verify waits).
  copy_db="$copy"
  local outbox processed claimed token held=0
  outbox="$(table_of outbox_messages OutboxMessage)"
  if [[ -n "$outbox" ]]; then
    processed="$(column_of "$outbox" processed_at ProcessedAt)"; claimed="$(column_of "$outbox" claimed_until ClaimedUntil)"; token="$(column_of "$outbox" claim_token ClaimToken)"
    [[ -n "$processed" && -n "$claimed" && -n "$token" ]] || die "the outbox table has no processed/claimed/claim-token columns Rask knows"
    held="$(pg -d "$copy" -c "WITH h AS (UPDATE public.$outbox SET $claimed = '9999-12-31', $token = gen_random_uuid() WHERE $processed IS NULL RETURNING 1) SELECT count(*) FROM h")"
  fi
  echo "   $held unprocessed outbox messages held in the copy: none will run"
}

# Every table's exact count as "schema.table|n", sorted.
counts() {
  printf '%s\n' "SELECT format('SELECT %L || ''|'' || count(*) FROM %I.%I', n.nspname || '.' || c.relname, n.nspname, c.relname)
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\_%'
    ORDER BY 1 \gexec" | pg -d "$1" | LC_ALL=C sort -t"|" -k1,1
}

# now() as the newest row's column holds moments: as it is for timestamptz, else the wall clock of $newest_zone (or UTC)
now_for_newest() {
  local type; type="$(pg -d "$1" -c "SELECT format_type(atttypid, atttypmod) FROM pg_attribute WHERE attrelid = to_regclass('$newest_table') AND attname = '$newest_column'")"
  if [[ "$type" == "timestamp with time zone" ]]; then echo "now()"; else echo "(now() AT TIME ZONE '${newest_zone:-UTC}')"; fi
}

snapshot() {
  local copy="$1" name="$2" dir i; dir="$(state "$copy")"
  [[ "$name" =~ ^[a-z]+$ ]] || die "'$name' is no snapshot name"
  counts "$copy" > "$dir/$name.counts"
  # the migrations applied by then
  pg -d "$copy" -c "SELECT \"MigrationId\" FROM $history ORDER BY 1" > "$dir/$name.history"
  # the newest row's moment as stored, among those not dated past tomorrow (a wrong clock may have left some far ahead,
  # counted apart): no migration may move it
  if [[ -n "$newest_table" ]]; then
    local now; now="$(now_for_newest "$copy")"
    pg -d "$copy" -c "SELECT to_char(max(\"$newest_column\"), 'YYYY-MM-DD\"T\"HH24:MI:SS.US') FROM $newest_table WHERE \"$newest_column\" < $now + interval '1 day'" > "$dir/$name.newest"
    pg -d "$copy" -c "SELECT count(*) FROM $newest_table WHERE \"$newest_column\" >= $now + interval '1 day'" > "$dir/$name.future"
  fi
  # the app's own checks (.rask/rehearsal/checks/*.sql): what each answers, kept on the box
  for i in "${!check_names[@]}"; do
    base64 -d <<< "${check_sql[$i]}" | pg -d "$copy" | tr -d '[:blank:]\r' | sed '/^$/d' | LC_ALL=C sort > "$dir/$name.check.${check_names[$i]}"
  done
  echo "== snapshot $name: $(wc -l < "$dir/$name.counts") tables, $(awk -F'|' '{ s += $2 } END { print s }' "$dir/$name.counts") rows"
}

# The connection string the app has in production, pointed at the copy.
copy_cs() {
  [[ -f "$home/connection-string" ]] || die "no $home/connection-string: the app's connection string, kept where the server was set up"
  sed -E "s/(^|;)[[:space:]]*(Database|DB)[[:space:]]*=[^;]*/\1Database=$1/I" "$home/connection-string" | tr -d '\n'
}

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
  local dir bad=0 i; dir="$(state "$copy")"; copy_db="$copy"
  echo "== migrations in [$copy]'s history"
  local missing=""
  (( $# )) && missing="$(pg -d "$copy" -c "SELECT string_agg(v.id, ' ') FROM (VALUES $(id_values "$@")) AS v(id) WHERE NOT EXISTS (SELECT 1 FROM $history h WHERE h.\"MigrationId\" = v.id)")"
  if [[ -n "$missing" ]]; then echo "!! not applied: $missing"; bad=1; else echo "   all $# applied"; fi

  echo "== Rask's key types"
  pg -d "$copy" -c "SELECT c.relname || '.' || a.attname || ' ' || format_type(a.atttypid, a.atttypmod) FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relkind = 'r' AND c.relname IN ('jobs', 'outbox_messages', 'recurring_job_states', 'Job', 'OutboxMessage', 'RecurringJobState')
      AND a.attname IN ('id', 'tenant_id', 'user_id', 'claim_token', 'batch', 'Id', 'TenantId', 'UserId', 'ClaimToken', 'Batch') AND NOT a.attisdropped ORDER BY 1" | sed 's/^/   /'
  local wrong; wrong="$(pg -d "$copy" -c "SELECT string_agg(c.relname || '.' || a.attname || ' is ' || format_type(a.atttypid, a.atttypmod), ', ') FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public' AND c.relname IN ('jobs', 'outbox_messages', 'Job', 'OutboxMessage') AND a.attname IN ('id', 'Id') AND a.atttypid <> 'uuid'::regtype")"
  [[ -z "$wrong" ]] || { echo "!! $wrong"; bad=1; }

  echo "== tables a rebuild left behind"
  local left; left="$(pg -d "$copy" -c "SELECT string_agg(relname, ' ') FROM pg_class WHERE relkind = 'r' AND relname LIKE '%rask\_rebuild%'")"
  if [[ -n "$left" ]]; then echo "!! left behind: $left"; bad=1; else echo "   none"; fi

  # what the data steps' saves left the outbox to do - the handlers the app names - done before the copy is read
  local outbox; outbox="$(table_of outbox_messages OutboxMessage)"
  if (( ${#await_outbox[@]} )) && [[ -n "$outbox" ]]; then
    local like="" pattern waited=0 handler processed claimed
    handler="$(column_of "$outbox" handler Handler)"; processed="$(column_of "$outbox" processed_at ProcessedAt)"; claimed="$(column_of "$outbox" claimed_until ClaimedUntil)"
    for pattern in "${await_outbox[@]}"; do like+="${like:+ OR }$handler LIKE '${pattern//\'/\'\'}'"; done
    while (( waited < 900 )) && [[ "$(pg -d "$copy" -c "SELECT count(*) FROM public.$outbox WHERE $processed IS NULL AND ($claimed IS NULL OR $claimed < '9999-01-01') AND ($like)")" != 0 ]]; do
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
      # stored as the wall clock of $newest_zone (or UTC), or as an instant: no migration moves it, and it is not ahead of
      # the clock now
      local now line moved behind; now="$(now_for_newest "$copy")"
      line="$(pg -d "$copy" -c "SELECT floor(extract(epoch FROM (timestamp '$is' - timestamp '$was')) / 60)::bigint || '|' || floor(extract(epoch FROM ($now::timestamp - timestamp '$is')) / 60)::bigint")"
      IFS='|' read -r moved behind <<< "$line"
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
    pg -d "$copy" -c "DELETE FROM $history WHERE \"MigrationId\" = '$id'" >/dev/null
    if [[ -n "$(pg -d "$copy" -c "SELECT to_regclass('public.\"__RaskDataSteps\"')")" ]]; then
      pg -d "$copy" -c "DELETE FROM \"__RaskDataSteps\" WHERE \"MigrationId\" = '$id'" >/dev/null
    fi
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
      # a key minted IN THE COPY: the app keeps its hash (the query's :'TokenHash'), the copy is thrown away after
      secret="${query_prefix}$(openssl rand -hex 32)"; hash="$(printf '%s' "$secret" | sha256sum | cut -c1-64)"
      result="$(printf '%s\n' "$sql" | pg -d "$copy" -v "TokenHash=$hash" -1 | tr -d '[:space:]')"
      token="$secret" ;;
    jwt)
      # the query answers the token's claims; signed with the run's own key, which only this container accepts
      [[ -s "$dir/signing.key" ]] || die "a jwt query needs the run's key (rehearsal.signingKeyEnv)"
      local claims now header payload signature
      claims="$(printf '%s\n' "$sql" | pg -d "$copy" | tr -d '\r' | sed '/^$/d' | head -1)"
      [[ "$claims" == "{"*"}" ]] || { echo "!! the query gave no claims"; return 1; }
      now=$(date +%s)
      header="$(printf '%s' '{"alg":"HS256","typ":"JWT"}' | b64url)"
      payload="$(printf '%s,"iat":%s,"nbf":%s,"exp":%s}' "${claims%\}}" "$((now - 60))" "$((now - 60))" "$((now + 600))" | b64url)"
      signature="$(printf '%s.%s' "$header" "$payload" | openssl dgst -sha256 -mac HMAC -macopt "key:$(cat "$dir/signing.key")" -binary | b64url)"
      token="$header.$payload.$signature" ;;
    *)
      [[ -z "$sql" ]] || result="$(printf '%s\n' "$sql" | pg -d "$copy" | tr -d '[:space:]')" ;;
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
  pg -c "DROP DATABASE IF EXISTS \"$copy\" WITH (FORCE)" >/dev/null
  echo "== [$copy] dropped: $(pg -c "SELECT CASE WHEN count(*) = 0 THEN 'gone' ELSE 'STILL THERE' END FROM pg_database WHERE datname = '$copy'")"
  rm -rf "$(state "$copy")"
  echo "== snapshots and the run's key removed"
}

main() {
  local step="${1:?step}"; shift
  [[ $EUID -eq 0 ]] || die "run as root (sudo): it reads $home"
  [[ "$server" =~ ^[A-Za-z0-9][A-Za-z0-9_.-]{0,62}$ ]] || die "'$server' is no container's name"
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
