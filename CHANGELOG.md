# Changelog

## 0.1.1

**Changed**
- The module now reads the GW2 API only through Blish HUD's own API client, so it shares Blish HUD's cache and rate limit.
- The Refresh button is renamed **Update**.
- Under the Update button: how old the shown data is, and when the GW2 API will next renew the parts it caches (character bags every 5 min; legendary armory and map chests every hour). Updating before then shows the same numbers for those parts. Hover for the full list.

**Fixed**
- After the daily reset, a failed update is retried once a minute instead of every second.
- If security software blocks the module folder, Blish HUD now shows its message on how to allow it.
- If the GW2 API is busy, the message says so instead of a generic error.

**Today tab**
- Weekly Convergences: one waypoint button per convergence map (Outer Nayos, Mount Balrior, Nexus of Eternity), and the countdown now includes Nexus of Eternity.
- Outer Nayos waypoint renamed to its in-game name, Tower Courtyard WP.

## 0.1.0 - first release

Tracks one Obsidian armor set: light, medium or heavy, picked under Armor weight in the module settings.

- **Today**: daily and weekly tasks with live countdowns, status, waypoint buttons and Done / Skip ticks that clear at reset.
- **Timegate Plan**: bottleneck and finish date at your pace, days left per time-gated material, required masteries and Arcanum collections.
- **Materials**: have / need per material, trading post prices, gold still needed; item tooltips with counts per bag, bank and storage.
- **Pieces**: the six pieces in craft order with missing parts.
- **Map Gifts**: gifts per map, spare currency, lantern progress, vendor access, next step.
- **Guides**: 16 short guides with annotated maps, vendor lists, waypoints and links to the full guides.
- **Guide** button next to Wiki on Materials, Pieces and Map Gifts: opens the guide for that material at the right part.
- API access through Blish HUD permissions (no key to paste); refreshes every 5 minutes while the window is open.
