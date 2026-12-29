# Deploying to the new server

`.github/workflows/deploy.yml` (Actions → **Deploy** → Run workflow) builds a self-contained linux-x64
Release and deploys it over SSH. On the server, `deploy/remote-deploy.sh`:

- unpacks it into `/opt/dragonblight/releases/<commit>`
- starts Redis and Postgres from `docker-compose.yml` (if Docker is installed)
- installs `dragonblight.service`
- points `/opt/dragonblight/current` at the new release and restarts the service
- checks `http://127.0.0.1:5000/` and switches back to the previous release if the new one doesn't respond
- keeps the last 5 releases

## One-time server setup (Ubuntu)

1. Install Docker with the compose plugin:

   ```bash
   curl -fsSL https://get.docker.com | sudo sh
   ```

2. Create the environment file. The app and docker compose both read it:

   ```bash
   sudo mkdir -p /etc/dragonblight
   sudo tee /etc/dragonblight/dragonblight.env >/dev/null <<'EOF'
   POSTGRES_PASSWORD='change-me'
   ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=dragonblight;Username=dragonblight;Password=change-me'
   Redis__ConnectionString=localhost:6379
   Lfg__PublicUrl='https://dragonblight.io'
   EOF
   sudo chmod 600 /etc/dragonblight/dragonblight.env
   ```

   `Lfg__PublicUrl` is the site's address, without a trailing slash. LFG's Battle.net sign-in sends players back to
   `<Lfg__PublicUrl>/api/Lfg/BattleNetCallback`. Register that URL as a redirect URL on the Battle.net client in
   `BattlenetApi` (https://develop.battle.net/access/clients), along with `https://localhost:5173/api/Lfg/BattleNetCallback`
   for local development. Without `Lfg__PublicUrl`, the site uses `https://dragonblight.io` (and `https://localhost:5173`
   on a local development run).
   Sign-in asks for the `openid` and `wow.profile` scopes: the account's WoW characters are imported from it, and their
   ratings are read with the site's own API token.
   To sign in with a different Battle.net client than `BattlenetApi`, set `Lfg__ClientId` and `Lfg__ClientSecret`.
   To lead the board with an example posting, name a character as `region/realm/name`:
   `Lfg__ExampleRetail=us/nazjatar/Killy` (and `Lfg__ExampleClassic` for MoP Classic). Leave it unset for none.

   LFG emails players when the queue finds them a group. They go through any SMTP server; for Resend:
   ```
   Email__Host=smtp.resend.com
   Email__Port=587
   Email__User=resend
   Email__Password='<Resend API key>'
   Email__From='Dragonblight <lfg@your-domain>'
   Email__ReplyTo='admin.dragonblight@gmail.com'
   ```
   Resend only sends from a domain verified in its dashboard, so `Email__From` has to be on that domain, not Gmail.
   Without `Email__Host`, emails are only written to the log.

   Supporters (optional): players who connect their Patreon account on the Account page get the supporter badge while
   they are paying members, and can add a Twitch channel for the home page. See [Patreon](#patreon) for the values:
   ```
   Patreon__ClientId='<client id>'
   Patreon__ClientSecret='<client secret>'
   Patreon__CampaignId='<campaign id>'
   Patreon__WebhookSecret='<webhook secret>'
   ```
   Any paid tier counts. `Patreon__TierIds='123,456'` limits it to those tiers. Without the first three, connecting
   Patreon is off; without the webhook secret, changes on Patreon show within a day instead of at once.

   Use the same password on both lines.

3. Install Nginx. Proxy to `127.0.0.1:5000` and serve `/gear-planner` the same way the old server does
   (see `EC2-MIGRATION-PLAN.md`).

   The site counts profile views and limits damage sims by the visitor's IP address, so Nginx has to take it from
   Cloudflare and from nobody else. Without this a visitor can send a `CF-Connecting-IP` header of their own and pass as
   someone new each time. Write Cloudflare's addresses to a file (run it again when https://www.cloudflare.com/ips/
   changes):
   ```bash
   { curl -fsS https://www.cloudflare.com/ips-v4; echo; curl -fsS https://www.cloudflare.com/ips-v6; echo; } \
     | sed '/^$/d; s/.*/set_real_ip_from &;/' | sudo tee /etc/nginx/cloudflare-ips.conf
   ```
   In the site's `server` block:
   ```nginx
   include /etc/nginx/cloudflare-ips.conf;
   real_ip_header CF-Connecting-IP;
   ```
   In the `location` that proxies to `127.0.0.1:5000`, next to its other `proxy_set_header` lines (a `location` with any
   of its own ignores the ones from `server`):
   ```nginx
   proxy_set_header X-Real-IP $remote_addr;
   proxy_set_header X-Forwarded-For $remote_addr;
   # replaces what the client sent; behind Cloudflare it is the same address
   proxy_set_header CF-Connecting-IP $remote_addr;
   ```
   `$remote_addr` is then the visitor's address for requests from Cloudflare, and the sender's own for any other. Check
   with `sudo nginx -t`, then `sudo systemctl reload nginx`.

4. Give the SSH user passwordless `sudo`. This is already set up for `ubuntu` on Lightsail/EC2 images.

5. Set up daily Postgres backups (see [Backups](#backups)).

## Patreon

Everything here is done signed in as the creator of the campaign.

1. Create an API v2 client at https://www.patreon.com/portal/registration/register-clients. Its redirect URIs are
   `https://dragonblight.io/api/Supporter/PatreonCallback`, and `https://localhost:5173/api/Supporter/PatreonCallback`
   for local development (`Lfg__PublicUrl` decides which one the site uses). The client's id and secret are
   `Patreon__ClientId` and `Patreon__ClientSecret`.
2. The campaign's id is `Patreon__CampaignId`. With the client's Creator's Access Token:
   ```bash
   curl -H "Authorization: Bearer <creator's access token>" -A "Dragonblight - Website" \
     https://www.patreon.com/api/oauth2/v2/campaigns
   ```
   It is `data[0].id`. The site itself doesn't use that token.
3. Create a webhook at https://www.patreon.com/portal/registration/register-webhooks to
   `https://dragonblight.io/api/Supporter/PatreonWebhook` with the triggers `members:create`, `members:update`,
   `members:delete`, `members:pledge:create`, `members:pledge:update` and `members:pledge:delete`. Its secret is
   `Patreon__WebhookSecret`.

The site asks Patreon again about every connected player once a day, which catches webhooks that were missed.
Changing the client secret makes the stored tokens unreadable: players keep their badge and the webhook still updates
them, but the daily check stops until they press Reconnect on the Account page. Without that and without a webhook,
the badge ends 40 days after their next charge was due, or after 400 days when Patreon didn't say when that is.

## Damage sims

The compare page's damage sim runs [SimulationCraft](https://github.com/simulationcraft/simc) on the server. The deploy
compiles it with `deploy/simc/build.sh` and ships it as `app/simc/simc`; it is compiled again only when something in
`deploy/simc` changes. If that fails, or the server's Ubuntu is too old for the program, the site goes out without the
sim. Sims run one at a time at the lowest priority (`nice`), and a result is kept for a day.
When that build is broken, untick "Compile the sim engine" when starting a deploy, so that it isn't tried again.

Optional lines for the environment file, with their defaults:

```
Simulation__Threads=<half the cores, 4 at most>
Simulation__Iterations=10000
Simulation__TimeoutSeconds=600
Simulation__MaxQueue=20
```

One comparison takes 10 to 60 seconds of CPU time on a fast desktop core, and about 200 MB of memory. `Simulation__Path`
points the site at another SimulationCraft program, which is how to use one in local development.

After a game patch, change `SIMC_COMMIT` in `deploy/simc/build.sh` to a newer SimulationCraft commit.

## Backups

Postgres and Redis data live in the Docker volumes `dragonblight_pgdata` and `dragonblight_redis_data`.
Deploys, restarts and reboots leave them alone. `docker compose down -v`, `docker volume rm`/`prune`,
or deleting the instance without a snapshot will lose them.

### Daily Postgres dumps

This keeps 14 days of dumps on the server:

```bash
sudo mkdir -p /var/backups/dragonblight
sudo tee /etc/cron.d/dragonblight-backup >/dev/null <<'EOF'
0 4 * * * root docker exec dragonblight_postgres_container pg_dump -U dragonblight -d dragonblight -Fc > /var/backups/dragonblight/pg-$(date +\%F).dump && find /var/backups/dragonblight -name 'pg-*.dump' -mtime +14 -delete
EOF
```

These dumps are on the same disk as the database. Also turn on Lightsail automatic snapshots
(instance → Snapshots), or copy the dumps somewhere else, so losing the server doesn't lose the data.

### Manual backup

```bash
docker exec dragonblight_postgres_container \
  pg_dump -U dragonblight -d dragonblight -Fc > ~/dragonblight-$(date +%F).dump
```

From your own machine: `scp <user>@<host>:~/dragonblight-*.dump .`

### Restore

```bash
docker exec -i dragonblight_postgres_container \
  pg_restore -U dragonblight -d dragonblight --clean --if-exists < dragonblight-YYYY-MM-DD.dump
```

## GitHub secrets

| Secret | Value |
|---|---|
| `DEPLOY_HOST` | Server IP or hostname |
| `DEPLOY_USER` | SSH user, e.g. `ubuntu` |
| `DEPLOY_KEY` | Private key for that user |
| `PROD_KNOWN_HOSTS` | Output of `ssh-keyscan -H <host>`. Check it against `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` on the server |

The deploy also uses the existing `BATTLENETAPICLIENTS`, `TWITCHAPICLIENTID` and `TWITCHAPICLIENTSECRET`.
`LFG_CLIENT_ID` and `LFG_CLIENT_SECRET` are LFG's Battle.net sign-in client; the deploy writes them into
`Lfg:ClientId` and `Lfg:ClientSecret`. Without them, sign-in uses the `BattlenetApi` client.
`PATREON_CLIENT_ID`, `PATREON_CLIENT_SECRET`, `PATREON_CAMPAIGN_ID` and `PATREON_WEBHOOK_SECRET` are optional; the deploy
writes the ones that are set into the `Patreon` section, instead of the environment file.

## Useful commands on the server

```bash
systemctl status dragonblight
journalctl -u dragonblight -f
ls -l /opt/dragonblight/current
docker compose -f /opt/dragonblight/compose/docker-compose.yml --env-file /etc/dragonblight/dragonblight.env ps
```
