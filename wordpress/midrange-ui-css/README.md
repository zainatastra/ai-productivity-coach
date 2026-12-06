# MIDRANGE UI CSS

The stylesheet that the **MIDRANGE UI Polish** WordPress plugin loads from GitHub.
Push a change here and the site picks it up within about 5 minutes. No plugin upload needed.

- `polish.css` is the only file the plugin reads.
- This folder is the single source of truth. `wordpress/build-ui-plugin.sh` copies it into the plugin as the offline fallback.

## How it is used

1. Put this folder's contents in its own GitHub repository (public is simplest).
2. In WordPress open **Settings > MIDRANGE UI Polish**, enter `owner/repo`, the branch and the file path, and save.
3. Staging follows `main`. The live site follows `release`.

## Release flow

1. Edit `polish.css` and push to `main`. Staging updates within minutes.
2. Check staging.
3. Move `release` to the tested commit (`git push origin main:release`). The live site updates.

## Rules for this file

- Plain CSS only. Anything containing `</style`, `<script` or `<?php` is refused by the plugin.
- Keep it under 400 KB.
- If the file is empty, missing or refused, the site keeps the last good CSS.
