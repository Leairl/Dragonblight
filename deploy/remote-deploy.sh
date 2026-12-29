#!/usr/bin/env bash
# Runs on the server as root, called by .github/workflows/deploy.yml.
# Unpacks a release next to the previous ones, backs up the database, switches the "current" symlink, restarts the
# service, and switches back to the previous release if the new one doesn't answer on port 5000.
# Everything printed here ends up in the public Actions log, so no app logs or settings.
set -euo pipefail
umask 027

release="$1"   # commit sha
bundle="$2"    # uploaded tarball

app_dir=/opt/dragonblight
releases="$app_dir/releases"
env_file=/etc/dragonblight/dragonblight.env
unit=/etc/systemd/system/dragonblight.service
health_url=http://127.0.0.1:5000/
keep=5

# owns the releases together with root, and dragonblight.service runs with it, so that nobody else on the server can
# read appsettings.json. Not named "dragonblight": the service's own throwaway user is, and that name has to stay free
group=dragonblight-app

postgres=dragonblight_postgres_container
backups=/var/backups/dragonblight
keep_backups=3
reserve_kb=1048576   # disk space that always stays free: 1 GB

target=""
old_unit=""
switched=no

cleanup() {
    # the bundle and the release hold the site's secrets
    rm -f "$bundle"
    if [ -n "$old_unit" ]; then
        rm -f "$old_unit"
    fi
    if [ "$switched" = no ] && [ -n "$target" ]; then
        rm -rf "$target"
    fi
}
trap cleanup EXIT

# only for before the switch
stop() {
    echo "$1" >&2
    echo "deploy stopped, the running site was not changed" >&2
    exit 1
}

if ! [[ "$release" =~ ^[0-9a-f]{7,40}$ ]]; then
    stop "not a commit: $release"
fi
if [ ! -f "$env_file" ]; then
    stop "missing $env_file - see deploy/README.md for the one-time server setup"
fi
chown root:root "$env_file"
chmod 600 "$env_file"

# earlier versions of the deploy uploaded to fixed names, and left them there when they failed
rm -f /tmp/dragonblight-*.tgz /tmp/dragonblight-deploy.sh

if ! getent group "$group" >/dev/null; then
    groupadd --system "$group"
fi

# root:$group, nothing for others
lock_down() {
    chown -hR "root:$group" "$1"
    chmod -R u=rwX,g=rX,o= "$1"
}

live="$(readlink -f "$app_dir/current" || true)"

install -d -m 755 "$app_dir" "$releases"
target="$releases/$release"
# the same commit again: the running site keeps its files until the new copy is up
if [ "$target" = "$live" ]; then
    target="$target-$(date -u +%Y%m%d%H%M%S)"
fi
rm -rf "$target"
mkdir -m 700 "$target"
tar -xzf "$bundle" -C "$target" --no-same-owner --no-same-permissions
rm -f "$bundle"
chmod +x "$target/app/Dragonblight_Website.Server"
if [ -f "$target/app/simc/simc" ]; then
    chmod +x "$target/app/simc/simc"
fi
lock_down "$target"
touch "$target"

# The sim engine is compiled on GitHub's machines. One that can't run here (older libraries, another processor) would fail
# every damage sim, so it has to finish a short fight; without it the site leaves the sims out.
simc="$target/app/simc/simc"
if [ -f "$simc" ]; then
    if ! (cd /tmp && env -i PATH=/usr/bin:/bin timeout 60 \
        setpriv --reuid=nobody --regid="$group" --clear-groups --no-new-privs --inh-caps=-all --bounding-set=-all \
        "$simc" pvp=1 mage=Check level=90 race=human spec=fire \
        iterations=20 threads=1 max_time=30 output=/dev/null >/dev/null); then
        echo "the sim engine doesn't run on this server - deploying without damage sims" >&2
        rm -f "$simc"
    fi
fi

sql() {
    docker exec "$postgres" psql -X -q -tA -U dragonblight -d dragonblight -v ON_ERROR_STOP=1 "$@"
}

postgres_running() {
    [ "$(docker inspect -f '{{.State.Running}}' "$postgres" 2>/dev/null)" = true ]
}

# These two are called with ||, which turns "set -e" off inside them, so every step checks itself
backup_database() {
    local tables size_kb free_kb file
    tables="$(sql -c "SELECT count(*) FROM pg_stat_user_tables")" || return 1
    if [ "$tables" = 0 ]; then
        echo "the database is empty, no backup needed"
        return 0
    fi

    install -d -m 700 -o root -g root "$backups" || return 1
    # the daily dumps used to be readable by everyone
    find "$backups" -maxdepth 1 -type f -name '*.dump' -exec chmod 600 {} + || return 1

    # a dump is compressed and leaves the indexes out: half the database's size is more than it needs
    size_kb="$(sql -c "SELECT pg_database_size(current_database()) / 1024")" || return 1
    free_kb="$(df -Pk "$backups" | awk 'NR == 2 { print $4 }')" || return 1
    if [ "$free_kb" -lt $((size_kb / 2 + reserve_kb)) ]; then
        echo "not enough disk space for a backup: $((free_kb / 1024)) MB free, database is $((size_kb / 1024)) MB" >&2
        return 1
    fi

    file="$backups/pre-deploy-$(date -u +%Y%m%d-%H%M%S).dump"
    if ! (umask 077 && docker exec "$postgres" pg_dump -U dragonblight -d dragonblight -Fc > "$file.partial") ||
        ! docker exec -i "$postgres" pg_restore --list < "$file.partial" >/dev/null; then
        rm -f "$file.partial"
        return 1
    fi
    mv "$file.partial" "$file" || return 1
    echo "database backed up to $file"

    find "$backups" -maxdepth 1 -type f -name 'pre-deploy-*.dump' | sort | head -n -"$keep_backups" | xargs -r rm -f
}

# The ActivityIndex migration builds this index before the site starts to listen, which on a big table takes longer than
# the health check waits. Built here first, without blocking the running site, the migration finds it and moves on.
prepare_index() {
    local index='"IX_RatingSnapshots_Flavor_Region_Bracket_RecordedAt"'
    local table='"RatingSnapshots"'
    local valid size_kb free_kb
    if [ "$(sql -c "SELECT to_regclass('$table') IS NOT NULL")" != t ]; then
        # a query that failed is not a missing table
        sql -c "SELECT 1" >/dev/null || return 1
        return 0
    fi
    valid="$(sql -c "SELECT indisvalid FROM pg_index WHERE indexrelid = to_regclass('$index')")" || return 1
    if [ "$valid" = t ]; then
        return 0
    fi
    if [ "$valid" = f ]; then
        echo "removing an unfinished index"
        sql -c "SET statement_timeout = '10min'" -c "DROP INDEX CONCURRENTLY IF EXISTS $index" || return 1
    fi

    size_kb="$(sql -c "SELECT pg_table_size('$table') / 1024")" || return 1
    free_kb="$(docker exec "$postgres" df -Pk /var/lib/postgresql/data | awk 'NR == 2 { print $4 }')" || return 1
    if [ "$free_kb" -lt $((size_kb + reserve_kb)) ]; then
        echo "not enough disk space for the index: $((free_kb / 1024)) MB free, table is $((size_kb / 1024)) MB" >&2
        return 1
    fi

    echo "building the activity index"
    if ! sql -c "SET statement_timeout = '30min'" \
        -c "CREATE INDEX CONCURRENTLY $index ON $table (\"Flavor\", \"Region\", \"Bracket\", \"RecordedAt\")"; then
        # an unfinished index would still slow down every write
        sql -c "SET statement_timeout = '10min'" -c "DROP INDEX CONCURRENTLY IF EXISTS $index" || true
        return 1
    fi
}

# redis and postgres; "up" leaves running containers alone when nothing in the compose file changed
if command -v docker >/dev/null 2>&1; then
    backed_up=no
    # before "up", which can replace the container
    if postgres_running; then
        backup_database || stop "the database backup failed"
        backed_up=yes
    fi
    install -d -m 755 "$app_dir/compose"
    install -m 644 "$target/deploy/docker-compose.yml" "$app_dir/compose/docker-compose.yml"
    if ! docker compose -f "$app_dir/compose/docker-compose.yml" --env-file "$env_file" up -d --wait --wait-timeout 600; then
        echo "redis or postgres didn't come up, check them on the server with: docker ps -a" >&2
        exit 1
    fi
    if [ "$backed_up" = no ]; then
        backup_database || stop "the database backup failed"
    fi
    prepare_index || stop "building the activity index failed"
else
    echo "docker not installed - skipping redis/postgres and the backup, assuming they're already running" >&2
fi

if ! cmp -s "$target/deploy/dragonblight.service" "$unit"; then
    if [ -f "$unit" ]; then
        old_unit="$(mktemp)"
        cp "$unit" "$old_unit"
    fi
    install -m 644 "$target/deploy/dragonblight.service" "$unit"
    systemctl daemon-reload
    systemctl enable dragonblight
fi

# a restart that fails is left to healthy(), so that it ends in a rollback
switch_to() {
    ln -sfn "$1" "$app_dir/current.tmp"
    mv -Tf "$app_dir/current.tmp" "$app_dir/current"
    systemctl reset-failed dragonblight 2>/dev/null || true
    systemctl restart dragonblight || true
}

healthy() {
    for _ in $(seq 1 60); do
        if curl -fs --max-time 10 -o /dev/null "$health_url"; then
            return 0
        fi
        sleep 2
    done
    return 1
}

switched=yes
switch_to "$target"

if healthy; then
    echo "deployed $release"
else
    echo "release $release did not come up:" >&2
    systemctl show dragonblight -p ActiveState,SubState,Result,ExecMainStatus,NRestarts >&2 || true
    echo "the reason is in the log on the server: sudo journalctl -u dragonblight -n 200" >&2
    if [ -n "$live" ] && [ -d "$live" ]; then
        echo "rolling back to $live" >&2
        # the old release goes back to the unit it ran with, in case the new one is the problem
        if [ -n "$old_unit" ]; then
            install -m 644 "$old_unit" "$unit"
            systemctl daemon-reload
        fi
        switch_to "$live"
        if healthy; then
            echo "rollback is up" >&2
        else
            echo "rollback did not come up either" >&2
        fi
        rm -rf "$target"
    fi
    exit 1
fi

# keep the newest $keep releases, never the one that's live
# shellcheck disable=SC2012  # the names are commits, and ls sorts by time
ls -1dt "$releases"/*/ | tail -n +$((keep + 1)) | while read -r old; do
    [ "$(readlink -f "$old")" = "$(readlink -f "$app_dir/current")" ] || rm -rf "$old"
done

# releases from before $group existed. Only now: the previous site needed its files until it was stopped
for old in "$releases"/*/; do
    lock_down "${old%/}"
done
