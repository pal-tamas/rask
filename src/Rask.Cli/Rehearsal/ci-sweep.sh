# shellcheck disable=SC2154 # the settings (db, home, server, ...) are assigned above this text by the CLI
# `rask ci sweep`'s box side (src/Rask.Cli/Rehearsal/ci-sweep.sh): what CI left on the box, removed. The CLI runs it as
# root:  ssh deploy@box sudo bash -c '<settings + this script>' ci-sweep <build-cache-age>
#
# Removed, and each one named: the rehearsal copies a killed `rask db rehearse` left (databases <db>_rehearsal_<run>_<n>,
# containers and images <db>-rehearsal-*, their backup files and snapshots) once they are six hours old - no rehearsal
# runs that long, so a live one is never touched; dangling images; the Docker build cache older than <build-cache-age>.
# NEVER touched: any other database or container (production's, the database server, another app's), any volume, any
# tagged image (`docker image prune` without -a). Prints `df -h /` and `docker system df` before and after.
#
# The settings (db, home, server) are assigned above this text by the CLI, every value single-quoted.
set -euo pipefail

prefix="${db//_/-}"
old_minutes=360   # six hours: older than any rehearsal

die() { echo "ci-sweep: $*" >&2; exit 2; }

report() {
  echo "== $1: $(df -h / | awk 'NR==2 {print $3 " of " $2 " used (" $5 ")"}')"
  docker system df | sed 's/^/   /'
}

# sqlcmd as sa inside the database server's container; the password in the environment, never on a command line.
sa() {
  local pw; pw="$(sed -n 's/^MSSQL_SA_PASSWORD=//p' "$home/sa.env")"
  docker exec -e SQLCMDPASSWORD="$pw" "$server" /opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa -h -1 -W "$@"
}

older() { (( $(date +%s) - $(date -d "$(docker inspect -f '{{.Created}}' "$1")" +%s) > old_minutes * 60 )); }

stale_rehearsals() {
  local name
  # awk, not grep: a grep that finds none fails, and pipefail would take that for an error
  for name in $(docker ps -a --format '{{.Names}}' | awk -v re="^${prefix}-rehearsal-[0-9]+-[0-9]+\$" '$0 ~ re'); do
    older "$name" || continue
    docker rm -f "$name" >/dev/null && echo "== a stale rehearsal container removed: $name"
  done
  for name in $(docker images --format '{{.Repository}}:{{.Tag}}' | awk -v re="^${prefix}-rehearsal:" '$0 ~ re'); do
    older "$name" || continue
    docker rmi -f "$name" >/dev/null && echo "== a stale rehearsal image removed: $name"
  done
  if docker inspect "$server" >/dev/null 2>&1 && [[ -f "$home/sa.env" ]]; then
    for name in $(sa -Q "SET NOCOUNT ON; SELECT name FROM sys.databases WHERE name LIKE N'${db//_/[_]}[_]rehearsal[_]%' AND create_date < DATEADD(MINUTE, -$old_minutes, GETDATE())"); do
      [[ "$name" =~ ^${db}_rehearsal_[0-9]{1,20}_[0-9]{1,4}$ ]] || { echo "!! '$name' is no rehearsal copy's name: left alone"; continue; }
      sa -Q "ALTER DATABASE [$name] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$name]" >/dev/null \
        && echo "== a stale rehearsal copy dropped: $name"
    done
  fi
  # PostgreSQL: a copy keeps when it was made in its comment ('rask rehearsal <epoch>'); every server on the box is asked
  local pg cutoff; cutoff=$(( $(date +%s) - old_minutes * 60 ))
  for pg in $(docker ps --format '{{.Names}} {{.Image}}' | awk '$2 ~ /^postgres(:|@|$)/ {print $1}'); do
    for name in $(docker exec -u postgres "$pg" psql -X -q -At -c "SELECT d.datname FROM pg_database d WHERE d.datname ~ '^${db}_rehearsal_[0-9]+_[0-9]+\$' AND coalesce(substring(shobj_description(d.oid, 'pg_database') FROM '^rask rehearsal ([0-9]+)\$')::bigint, 0) < $cutoff" 2>/dev/null); do
      [[ "$name" =~ ^${db}_rehearsal_[0-9]{1,20}_[0-9]{1,4}$ ]] || { echo "!! '$name' is no rehearsal copy's name: left alone"; continue; }
      docker exec -u postgres "$pg" psql -X -q -c "DROP DATABASE IF EXISTS \"$name\" WITH (FORCE)" >/dev/null \
        && echo "== a stale rehearsal copy dropped: $name ($pg)"
    done
  done
  local dir
  for dir in "$home/backup/rehearsal" "/var/tmp/$prefix-rehearsal"; do
    [[ -d "$dir" ]] || continue
    find "$dir" -mindepth 1 -maxdepth 1 -mmin +"$old_minutes" -print -exec rm -rf {} + | sed 's/^/== stale rehearsal files removed: /'
  done
}

main() {
  local age="${1:?build cache age, e.g. 72h}"
  [[ "$age" =~ ^[0-9]{1,4}h$ ]] || die "'$age' is no age (e.g. 72h)"
  [[ $EUID -eq 0 ]] || die "run as root (sudo): it reads $home"
  report before
  stale_rehearsals
  echo "== dangling images:"; docker image prune -f | tail -1
  echo "== build cache older than $age:"; docker builder prune -a -f --filter "until=$age" | tail -1
  report after
}

main "$@" < /dev/null
