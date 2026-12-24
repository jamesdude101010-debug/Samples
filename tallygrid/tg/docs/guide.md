# Host and user guide
Installation is in the README.

## Server management (host PC)
`start.bat`, `stop.bat`, `restart.bat` and `status.bat` control the server. `scripts\tallygrid.ps1` adds `ip`, `logs`, `doctor`, `firewall`, `autostart` and `no-autostart`.

## Connecting from another computer
1. Join the same Wi-Fi or LAN as the host, not a guest network.
2. Open the address shown by `status.bat`, for example `http://192.168.1.100:8000`, in a browser. Nothing needs installing.
3. Create an account, or use the one-hour password link from the administrator (Administration, Users, Create user).
4. A spreadsheet appears once its owner shares it with your email, as editor or viewer.

## Backup and restore
- Automatic backups are written to `data\backups` (every 24 hours and 14 kept, unless changed in `.env`). Manual ones: Administration, Backups, Back up now.
- Download or copy backups to another drive. They contain every account, including password hashes.
- Restore: Administration, Backups, choose a file, Restore, type RESTORE. It replaces all data, saves a `before-restore` backup first and signs everyone out. Unsent edits made before the restore are not applied.
- A new PC: install, copy the backup file into `data\backups`, sign in as administrator and restore it.

## Troubleshooting
| Problem | Do this |
|---|---|
| Anything unclear | Run `scripts\tallygrid.ps1 doctor`, then `logs` |
| "Did not start" | Check the PostgreSQL service is running and no other program uses the port |
| Host works, other computers do not | Run `firewall` as administrator, set the network to Private, turn off router client isolation |
| Address stopped working | Run `ip`; reserve a fixed address for the host in the router |
| Forgot the administrator password | Put a new `ADMIN_EMAIL` and `ADMIN_PASSWORD` in `.env`, restart, reset the old account |
