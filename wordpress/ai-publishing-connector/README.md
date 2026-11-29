# AI Publishing Connector (WordPress plugin for MIDRANGE)

One plugin for everything the AI Publishing engine does on the MIDRANGE site.

- **Connector** (since 1.0): lets the engine write providers, content and users through the REST API, authenticating with
  its own `X-API-Key` instead of the Authorization header. Settings → *AI Publishing Connector* shows the key.
- **Preview page** (since 1.12.0): `/ai-vorschau/<personal link>/` shows an invited company contact their provider page and
  pieces as they will look on MIDRANGE, before anything is public. Built live from the AI Publishing server on every visit
  (nothing is stored in WordPress), never indexed, never cached.

## Installing an update
Plugins → Add plugin → Upload plugin → choose the zip → *Replace current with uploaded*. Then open Settings → *AI Publishing
Connector* and check the **Preview page** section: the server address must point at the AI Publishing server.

## Switching the preview on
On the AI Publishing server set `Midrange__PreviewEnabled=true` (it is off by default, so nobody is sent to a page that does
not exist yet). The key shown in the plugin settings must be the same one the server has as `Midrange__ApiKey`.

## Files
- `ai-publishing-connector.php` – the connector and its settings page
- `includes/preview.php` – the preview page
- `../backups/ai-publishing-connector-1.11.0.php` – the version that was live before the preview was added
