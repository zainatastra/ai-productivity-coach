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

## 1.17.0: security hardening

- The API key now only works on this plugin's own routes (`/wp-json/aipc/v1/...`). Before, it let the connector act as the chosen administrator on the whole WordPress REST API.
- `link-user` no longer hands a profile that already belongs to another user to someone else (answers 409).
- On the "you already have an account" screen the person now also chooses a separate MIDRANGE password. The password of the engine login is only used to prove who they are and is no longer reused on MIDRANGE.

## 1.16.0: cover pictures on MIDRANGE pages

The engine now sends each piece's cover picture (`imageUrl`). The connector sets it as the featured image and fills the image field of the post type's ACF field group (a picture someone chose by hand is never replaced). Upload this version instead of 1.15.0.

## 1.15.0: "Send to MIDRANGE" publishes the profile

When the engine sends a profile with `publish: true`, the connector sets the `anbieter` post to *publish* and `anbieter_freigegeben` to `1`, so it appears under `/anbieter/` right away. Upload this version instead of 1.14.0.

## 1.14.0: existing company logins stay on MIDRANGE

If the invited email already has a company login, the same screen asks for that password and the engine checks it (needs `Firebase:WebApiKey` on the server). Other account kinds still sign in on the platform. Upload this version instead of 1.13.0.

## 1.13.0: account screen for invited MIDRANGE contacts (`/ai-einladung/`)

The invitation email for MIDRANGE links to `https://<midrange-site>/ai-einladung/?token=...`.
The visitor sees a screen inside the site's own header and footer and enters their full name and a password
(the email address comes from the invitation and is read only). Then:

1. The AI Publishing server creates the review-tool account (same email and password).
2. This plugin creates the MIDRANGE account (role `anbieter`), links it to the company's provider profile
   (`anbieter_user`, `_anbieter_profile_id`, as `link-user` does) and logs the person in.
3. The person is sent to `/anbieter-dashboard/`.

Safety rules built in:
- It uses the same API key as the preview page; the token alone cannot create anything without it.
- An email that already has a review-tool account signs in there instead (nothing is overwritten).
- An email that already has a WordPress user is not logged in and its password is never changed.
- The page is never cached or indexed and sends no referrer.

Needs on the AI Publishing server: `Midrange__PreviewEnabled=true` (the same switch as the preview page).
Until then, MIDRANGE invitations keep pointing to the normal invitation page on the AI Publishing site.
