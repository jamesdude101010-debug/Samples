# Tallygrid

A multi-user spreadsheet that runs on one PC and is used from browsers on the same local network.
All data is stored on that PC. After installation no internet connection is needed.

The Windows scripts have been syntax-checked but **not yet run on a real Windows PC**.

## Install on the server PC (Windows)
1. Install **Node.js 22 LTS** and **PostgreSQL 16** or newer (note the `postgres` password you choose).
2. Unzip Tallygrid into a folder such as `C:\Tallygrid`. Restrict that folder to trusted Windows accounts: `.env` and backups are in it.
3. Open **PowerShell as administrator** in that folder:

       powershell -ExecutionPolicy Bypass -File scripts\setup.ps1
       powershell -ExecutionPolicy Bypass -File scripts\tallygrid.ps1 firewall

4. Double-click `start.bat`. It prints the address to use, for example `http://192.168.1.100:8000`.

Setup asks for the administrator email, password and port, creates the database, limits PostgreSQL to this PC
and builds the application (this step downloads packages).

## Running it
| Task | Command |
|---|---|
| Start, stop, restart, status | `start.bat`, `stop.bat`, `restart.bat`, `status.bat` |
| Show the LAN address | `scripts\tallygrid.ps1 ip` |
| Start when Windows starts | `scripts\tallygrid.ps1 autostart` (administrator) |
| Server log | `scripts\tallygrid.ps1 logs` |
| Find out what is wrong | `scripts\tallygrid.ps1 doctor` |

`backup.bat` writes a backup from the command line. To upgrade an existing installation see `docs/UPGRADE_2026-12-25.md`.

The server restarts itself after a crash (the pause grows to 30 seconds if it keeps failing). `data\server.log` records each restart.

Keep the PC from sleeping. Give it a fixed address (a DHCP reservation in your router) so the link does not change.

## Firewall
The `firewall` command allows the port only from the local subnet, on Private and Domain networks. By hand,
in an administrator PowerShell:

    New-NetFirewallRule -DisplayName "Tallygrid" -Direction Inbound -Protocol TCP -LocalPort 8000 -Action Allow -Profile Private -RemoteAddress LocalSubnet

If Windows marks your Wi-Fi as Public, change it to Private. Never open port 5432, and do not forward
Tallygrid's port on your router.

## Administration
Sign in as the administrator and choose **Administration**: connected users, sessions, accounts (disable,
reset password link), audit log, back up, download, restore. Restoring replaces all data, takes a safety
backup first and signs everyone out. A backup is also written daily to `data\backups`
(`BACKUP_HOURS`, `BACKUP_KEEP`). Copy backups to another drive.

Forgot the administrator password: set `ADMIN_EMAIL` in `.env` to a new address with `ADMIN_PASSWORD`,
restart, sign in, and reset the old account.

## Check it on your network
1. On two other computers on the same Wi-Fi, open the server address and create different accounts.
2. Create a spreadsheet on one, share it with the other, and type on both.
3. Change the second person to viewer, then remove them.
4. Disconnect one computer's Wi-Fi, edit elsewhere, reconnect.
5. Run `restart.bat` and confirm the data is still there.

If another computer cannot connect: check the firewall rule, the Public/Private setting, and that the router's
"guest network" or "client isolation" is off.

## Development (any OS)
    npm ci
    cp .env.example .env      # set DATABASE_URL and ADMIN_PASSWORD
    npm run build:web && npm start
    npm test                  # uses in-process PGlite
    npm run typecheck
    python3 e2e/features.py http://localhost:8000     # needs Python Playwright and a running server
    python3 e2e/lan.py http://<lan-ip>:8000
Also `e2e/two_users.py`, `live.py`, `latency.py` and `perf.py`. Registration is limited to 10 per minute per
address, so wait or restart between browser test runs. Tests create accounts: use a throwaway database.

For the Vite dev server, set `APP_ORIGIN=http://localhost:5173` and run `npm run dev:web`.

## More
`docs/checklist.md` (what works and what does not), `docs/protocol.md`, `docs/screenshot-inventory.md`.
Dependency and package policy: `docs/dependency-policy.md`.
