<?php
/**
 * Plugin Name: AI Publishing Connector
 * Description: Lets the AI Publishing connector authenticate to the REST API with a custom X-API-Key header instead of the Authorization header, so it works behind server-level Basic Auth protection. Generates its own secret key, independent of your WordPress login password. Built for the real MIDRANGE "Provider" structure already on this site (no new post types registered). Since 1.12.0 it also serves the private preview page /ai-vorschau/ for invited company contacts. Since 1.14.0 it serves the account screen /ai-einladung/ where an invited MIDRANGE contact creates their MIDRANGE account.
 * Version: 1.17.0
 * Author: AI Publishing Engine
 */

if (!defined('ABSPATH')) {
    exit;
}

define('AIPC_OPTION_KEY', 'aipc_api_key');
define('AIPC_OPTION_USER_ID', 'aipc_auth_user_id');
define('AIPC_VERSION', '1.17.0');
// Where the preview page asks for its content (change it on the settings page if the AI Publishing server moves).
define('AIPC_DEFAULT_API', 'https://ai-productivity-coach-mlnn.onrender.com');

register_activation_hook(__FILE__, function () {
    if (!get_option(AIPC_OPTION_KEY)) {
        update_option(AIPC_OPTION_KEY, wp_generate_password(40, false, false));
    }
});

add_action('admin_menu', function () {
    add_options_page(
        'AI Publishing Connector',
        'AI Publishing Connector',
        'manage_options',
        'ai-publishing-connector',
        'aipc_render_settings_page'
    );
});

function aipc_render_settings_page() {
    if (!current_user_can('manage_options')) {
        return;
    }

    if (isset($_POST['aipc_action']) && check_admin_referer('aipc_settings')) {
        if ($_POST['aipc_action'] === 'regenerate') {
            update_option(AIPC_OPTION_KEY, wp_generate_password(40, false, false));
            echo '<div class="notice notice-success"><p>New API key generated. Update the connector with the new key below.</p></div>';
        } elseif ($_POST['aipc_action'] === 'save_user' && isset($_POST['aipc_user_id'])) {
            update_option(AIPC_OPTION_USER_ID, absint($_POST['aipc_user_id']));
            echo '<div class="notice notice-success"><p>Connector user updated.</p></div>';
        } elseif ($_POST['aipc_action'] === 'save_preview') {
            $api = aipc_preview_clean_api_url(isset($_POST['aipc_preview_api_url']) ? wp_unslash($_POST['aipc_preview_api_url']) : '');
            if ($api === null) {
                echo '<div class="notice notice-error"><p>Please enter a valid address starting with https:// (for example https://ai-productivity-coach-mlnn.onrender.com).</p></div>';
            } else {
                update_option(AIPC_OPTION_PREVIEW_API, $api);
                echo '<div class="notice notice-success"><p>Preview server address saved.</p></div>';
            }
        }
    }

    $key = get_option(AIPC_OPTION_KEY);
    $current_user_id = (int) get_option(AIPC_OPTION_USER_ID, 0);
    $admins = get_users(['role' => 'administrator']);
    ?>
    <div class="wrap">
        <h1>AI Publishing Connector</h1>

        <h2>API Key</h2>
        <p>Use this key in the connector's configuration as the <code>X-API-Key</code> header. It is separate from your WordPress login password and can be revoked at any time by regenerating it below.</p>
        <p><input type="text" readonly style="width:420px;font-family:monospace;" value="<?php echo esc_attr($key); ?>" onclick="this.select();"></p>
        <form method="post">
            <?php wp_nonce_field('aipc_settings'); ?>
            <input type="hidden" name="aipc_action" value="regenerate">
            <?php submit_button('Regenerate key', 'secondary'); ?>
        </form>

        <h2>Act as user</h2>
        <p>Choose which administrator account the connector acts as when it authenticates with the key above. The key only works on this plugin's own routes (<code>/wp-json/aipc/v1/</code>), not on the rest of the WordPress REST API.</p>
        <form method="post">
            <?php wp_nonce_field('aipc_settings'); ?>
            <input type="hidden" name="aipc_action" value="save_user">
            <select name="aipc_user_id">
                <option value="0">-- Select an administrator --</option>
                <?php foreach ($admins as $admin): ?>
                    <option value="<?php echo esc_attr($admin->ID); ?>" <?php selected($current_user_id, $admin->ID); ?>>
                        <?php echo esc_html($admin->user_login . ' (' . $admin->user_email . ')'); ?>
                    </option>
                <?php endforeach; ?>
            </select>
            <?php submit_button('Save'); ?>
        </form>

        <h2>Preview page</h2>
        <p>Company contacts invited to MIDRANGE are sent to <code><?php echo esc_html(home_url('/' . AIPC_PREVIEW_PATH . '/')); ?>&hellip;</code> to see their page before it is public. The page is built live from the AI Publishing server below, using the API key above. Nothing from the preview is stored on this site.</p>
        <form method="post">
            <?php wp_nonce_field('aipc_settings'); ?>
            <input type="hidden" name="aipc_action" value="save_preview">
            <p><label>AI Publishing server address<br>
                <input type="text" name="aipc_preview_api_url" style="width:420px;font-family:monospace;" value="<?php echo esc_attr(get_option(AIPC_OPTION_PREVIEW_API, AIPC_DEFAULT_API)); ?>">
            </label></p>
            <?php submit_button('Save'); ?>
        </form>
    </div>
    <?php
}

add_filter('rest_authentication_errors', function ($result) {
    if (!empty($result)) {
        return $result;
    }

    $provided_key = isset($_SERVER['HTTP_X_API_KEY']) ? $_SERVER['HTTP_X_API_KEY'] : null;
    if (empty($provided_key)) {
        return $result;
    }

    // The key only works on this plugin's own routes (since 1.17.0): a leaked key can never be used on the rest of the
    // WordPress REST API (users, plugins, other content).
    $route = isset($GLOBALS['wp']->query_vars['rest_route']) ? (string) $GLOBALS['wp']->query_vars['rest_route'] : '';
    if (strpos('/' . ltrim($route, '/'), '/aipc/v1/') !== 0) {
        return $result;
    }

    $stored_key = get_option(AIPC_OPTION_KEY);
    $user_id = (int) get_option(AIPC_OPTION_USER_ID, 0);

    if (empty($stored_key) || empty($user_id)) {
        return new WP_Error('aipc_not_configured', 'AI Publishing Connector is not fully configured yet (missing key or user).', ['status' => 500]);
    }

    if (!hash_equals($stored_key, (string) $provided_key)) {
        return new WP_Error('aipc_invalid_key', 'Invalid API key.', ['status' => 401]);
    }

    $user = get_user_by('id', $user_id);
    if (!$user) {
        return new WP_Error('aipc_invalid_user', 'Configured connector user no longer exists.', ['status' => 500]);
    }

    wp_set_current_user($user->ID);

    return true;
}, 20);

/**
 * Writes an AI Publishing provider into the real, existing "anbieter"
 * (Provider) post type and its real ACF fields - not a new post type of
 * our own. ACF fields aren't exposed through WordPress's normal REST meta
 * object, so this writes directly via update_post_meta(), the same table
 * ACF itself reads from.
 *
 * Idempotent: looks up an existing post by our own back-reference meta key
 * (aipc_source_provider_id, added alongside the real fields - invisible in
 * the ACF UI but harmless) before deciding whether to create or update.
 *
 * Created as a draft; when the request carries publish=true (the engine's "Send" button) it is published and the
 * approval flag is set. Without publish: the real site's own approval flag
 * (anbieter_freigegeben) is always left at "0" and never touched again on
 * update - the client's own moderation stays in control, exactly like the
 * EY ERIC "never approve automatically" rule.
 */
function aipc_set_meta($post_id, array $fields)
{
    foreach ($fields as $key => $value) {
        if ($value === null) continue;
        update_post_meta($post_id, $key, $value);
    }
}

/**
 * Sideloads $url as media attached to $post_id, reusing the attachment
 * already referenced by $existing_attachment_id when its source URL hasn't
 * changed - otherwise every re-send would pile up duplicate media library
 * entries for the same logo/banner.
 */
function aipc_sideload_image($url, $post_id, $existing_attachment_id = null)
{
    if (empty($url)) return null;

    if (!empty($existing_attachment_id)) {
        $previous_url = get_post_meta($existing_attachment_id, '_aipc_source_url', true);
        if ($previous_url === $url && get_post($existing_attachment_id)) {
            return $existing_attachment_id;
        }
    }

    require_once ABSPATH . 'wp-admin/includes/media.php';
    require_once ABSPATH . 'wp-admin/includes/file.php';
    require_once ABSPATH . 'wp-admin/includes/image.php';

    $id = media_sideload_image($url, $post_id, null, 'id');
    if (is_wp_error($id)) return null;

    update_post_meta($id, '_aipc_source_url', $url);
    return $id;
}

/**
 * Puts the piece's cover picture on the post (since 1.16.0): always as the featured image, and into the image field(s)
 * the post type's ACF field group has (the whitepaper/webinar templates show those). A picture someone chose by hand
 * is never replaced: only an empty field, or a picture this connector brought in earlier, is filled.
 */
function aipc_apply_cover_image($post_id, $post_type, $url)
{
    $url = esc_url_raw((string) $url);
    if ($url === '') return;

    $current = (int) get_post_thumbnail_id($post_id);
    if (!$current || get_post_meta($current, '_aipc_source_url', true) !== '') {
        $id = aipc_sideload_image($url, $post_id, $current ?: null);
        if ($id) set_post_thumbnail($post_id, $id);
    }

    if (!function_exists('acf_get_field_groups') || !function_exists('acf_get_fields')) return;

    $image_id = (int) get_post_thumbnail_id($post_id);
    if (!$image_id) return;

    $targets = [];
    foreach (acf_get_field_groups(['post_type' => $post_type]) as $group) {
        foreach ((array) acf_get_fields($group) as $field) {
            if (isset($field['type'], $field['name']) && $field['type'] === 'image') {
                $targets[] = $field['name'];
            }
        }
    }

    // Prefer fields that sound like a cover picture; otherwise the first image field.
    $preferred = array_values(array_filter($targets, function ($name) {
        return (bool) preg_match('/bild|image|titel|hero|cover|vorschau|thumb/i', $name);
    }));
    $names = $preferred ?: array_slice($targets, 0, 1);

    foreach ($names as $name) {
        $existing = (int) get_post_meta($post_id, $name, true);
        if (!$existing || get_post_meta($existing, '_aipc_source_url', true) !== '') {
            update_post_meta($post_id, $name, $image_id);
        }
    }
}

/**
 * Attaches a base64-encoded PDF as real media, reusing the existing attachment when the content
 * is unchanged (by hash, since a generated PDF has no stable source URL to compare like the logo/
 * banner images do) - otherwise every re-send would pile up duplicate media library entries.
 */
function aipc_attach_pdf_from_base64($base64, $filename, $post_id, $existing_attachment_id = null)
{
    if (empty($base64)) return $existing_attachment_id ?: null;

    $bytes = base64_decode($base64, true);
    if ($bytes === false) return $existing_attachment_id ?: null;

    $hash = md5($bytes);

    if (!empty($existing_attachment_id) && get_post($existing_attachment_id)) {
        if (get_post_meta($existing_attachment_id, '_aipc_pdf_hash', true) === $hash) {
            return $existing_attachment_id;
        }
        wp_delete_attachment($existing_attachment_id, true);
    }

    require_once ABSPATH . 'wp-admin/includes/media.php';
    require_once ABSPATH . 'wp-admin/includes/file.php';
    require_once ABSPATH . 'wp-admin/includes/image.php';

    $safe_name = sanitize_file_name($filename ?: 'whitepaper.pdf');
    $uploaded = wp_upload_bits($safe_name, null, $bytes);
    if (!empty($uploaded['error'])) return null;

    $attachment_id = wp_insert_attachment([
        'post_mime_type' => 'application/pdf',
        'post_title' => preg_replace('/\.pdf$/i', '', $safe_name),
        'post_status' => 'inherit',
    ], $uploaded['file'], $post_id);

    if (is_wp_error($attachment_id)) return null;

    wp_update_attachment_metadata($attachment_id, wp_generate_attachment_metadata($attachment_id, $uploaded['file']));
    update_post_meta($attachment_id, '_aipc_pdf_hash', $hash);

    return $attachment_id;
}

add_action('rest_api_init', function () {
    register_rest_route('aipc/v1', '/anbieter', [
        'methods' => 'POST',
        'permission_callback' => function () {
            return current_user_can('edit_posts');
        },
        'callback' => function (WP_REST_Request $request) {
            $data = $request->get_json_params();
            $source_provider_id = sanitize_text_field($data['sourceProviderId'] ?? '');
            if (empty($source_provider_id)) {
                return new WP_Error('aipc_missing_source_id', 'sourceProviderId is required.', ['status' => 400]);
            }

            $existing = get_posts([
                'post_type' => 'anbieter',
                'post_status' => 'any',
                'numberposts' => 1,
                'meta_key' => 'aipc_source_provider_id',
                'meta_value' => $source_provider_id,
            ]);

            $created = empty($existing);
            $name = sanitize_text_field($data['name'] ?? '');

            if ($created) {
                $post_id = wp_insert_post([
                    'post_type' => 'anbieter',
                    'post_title' => $name,
                    'post_status' => 'draft',
                ], true);
                if (is_wp_error($post_id)) {
                    return new WP_Error('aipc_create_failed', $post_id->get_error_message(), ['status' => 500]);
                }
            } else {
                $post_id = $existing[0]->ID;
                wp_update_post(['ID' => $post_id, 'post_title' => $name]);
            }

            $overview = sanitize_textarea_field($data['overview'] ?? '');
            $overview_html = $overview !== '' ? '<p>' . implode('</p><p>', array_map('esc_html', preg_split('/\r?\n+/', $overview))) . '</p>' : '';

            aipc_set_meta($post_id, [
                'anbieter_unternehmensname' => $name,
                'kurzbeschreibung' => sanitize_textarea_field($data['shortDescription'] ?? ''),
                'anbieter_beschreibung' => wp_kses_post($overview_html),
                'anbieter_webseite' => esc_url_raw($data['website'] ?? ''),
                'anbieter-email' => sanitize_email($data['email'] ?? ''),
                'anbieter_telefon' => sanitize_text_field($data['phone'] ?? ''),
                'anbieter_anschrift' => sanitize_textarea_field($data['address'] ?? ''),
                'aipc_source_provider_id' => $source_provider_id,
                'aipc_source_platform' => 'ai-publishing',
            ]);

            if (!empty($data['publish'])) {
                // "Send to MIDRANGE" publishes the profile right away: it shows in /anbieter/ (since 1.15.0).
                update_post_meta($post_id, 'anbieter_freigegeben', '1');
                if (get_post_status($post_id) !== 'publish') {
                    wp_update_post(['ID' => $post_id, 'post_status' => 'publish']);
                }
            } elseif ($created) {
                update_post_meta($post_id, 'anbieter_freigegeben', '0');
            }

            if (!empty($data['logoUrl'])) {
                $logo_id = aipc_sideload_image(esc_url_raw($data['logoUrl']), $post_id, (int) get_post_meta($post_id, 'anbieter_logo', true));
                if ($logo_id) update_post_meta($post_id, 'anbieter_logo', $logo_id);
            }
            if (!empty($data['bannerUrl'])) {
                $hero_id = aipc_sideload_image(esc_url_raw($data['bannerUrl']), $post_id, (int) get_post_meta($post_id, 'anbieter_hero', true));
                if ($hero_id) update_post_meta($post_id, 'anbieter_hero', $hero_id);
            }

            if (!empty($data['categories']) && is_array($data['categories'])) {
                $term_ids = [];
                foreach ($data['categories'] as $cat_name) {
                    $term = get_term_by('name', $cat_name, 'anbieter_kategorie');
                    if ($term) $term_ids[] = $term->term_id;
                }
                if (!empty($term_ids)) {
                    wp_set_object_terms($post_id, $term_ids, 'anbieter_kategorie');
                }
            }

            return new WP_REST_Response(['id' => $post_id, 'created' => $created], 200);
        },
    ]);
});

/**
 * Writes a synced content piece (article/whitepaper/webinar) into the real
 * existing post types. Real whitepaper/webinar posts expect artifacts we
 * don't generate yet (a real PDF file, a real scheduled date + meeting
 * link) - those fields are deliberately left blank for now; only the text
 * content and the link back to its provider are synced. Idempotent via the
 * same aipc_source_content_id back-reference pattern as the provider sync.
 */
add_action('rest_api_init', function () {
    register_rest_route('aipc/v1', '/content', [
        'methods' => 'POST',
        'permission_callback' => function () {
            return current_user_can('edit_posts');
        },
        'callback' => function (WP_REST_Request $request) {
            $data = $request->get_json_params();
            $source_content_id = sanitize_text_field($data['sourceContentId'] ?? '');
            $source_provider_id = sanitize_text_field($data['sourceProviderId'] ?? '');
            $anbieter_id = (int) ($data['anbieterId'] ?? 0);
            $type = sanitize_key($data['type'] ?? '');

            $post_type = ['article' => 'post', 'whitepaper' => 'whitepaper', 'webinar' => 'webinar'][$type] ?? null;
            if (!$post_type || empty($source_content_id) || empty($anbieter_id)) {
                return new WP_Error('aipc_invalid_request', 'type, sourceContentId and anbieterId are required.', ['status' => 400]);
            }

            $existing = get_posts([
                'post_type' => $post_type,
                'post_status' => 'any',
                'numberposts' => 1,
                'meta_key' => 'aipc_source_content_id',
                'meta_value' => $source_content_id,
            ]);

            $created = empty($existing);
            $title = sanitize_text_field($data['title'] ?? '');
            $body_html = wp_kses_post($data['bodyHtml'] ?? '');
            $excerpt = sanitize_textarea_field($data['excerpt'] ?? '');

            $post_args = ['post_type' => $post_type, 'post_title' => $title];
            if ($post_type === 'post') {
                // Articles render their own post_content normally, unlike
                // whitepaper/webinar which use custom fields on a shared template.
                $post_args['post_content'] = $body_html;
                $post_args['post_excerpt'] = $excerpt;
            }

            // A piece only reaches this endpoint once it has already been approved on the
            // AI Publishing side, so every send - create or re-send - publishes it directly;
            // unlike the provider profile itself, content sync is not a manual-publish step.
            $post_args['post_status'] = 'publish';

            if ($created) {
                $post_id = wp_insert_post($post_args, true);
                if (is_wp_error($post_id)) {
                    return new WP_Error('aipc_create_failed', $post_id->get_error_message(), ['status' => 500]);
                }
            } else {
                $post_id = $existing[0]->ID;
                $post_args['ID'] = $post_id;
                wp_update_post($post_args);
            }

            if ($post_type === 'whitepaper') {
                aipc_set_meta($post_id, [
                    'whitepaper_kurzbeschreibung' => $excerpt,
                    'whitepaper_beschreibung' => $body_html,
                ]);

                if (!empty($data['pdfBase64'])) {
                    $pdf_id = aipc_attach_pdf_from_base64(
                        $data['pdfBase64'],
                        sanitize_file_name($data['pdfFileName'] ?? 'whitepaper.pdf'),
                        $post_id,
                        (int) get_post_meta($post_id, 'whitepaper_pdf', true)
                    );
                    if ($pdf_id) {
                        update_post_meta($post_id, 'whitepaper_pdf', $pdf_id);
                    }
                }
            } elseif ($post_type === 'webinar') {
                aipc_set_meta($post_id, ['webinar_kurzbeschreibung' => $excerpt ?: $body_html]);
            }

            if (!empty($data['imageUrl'])) {
                aipc_apply_cover_image($post_id, $post_type, $data['imageUrl']);
            }

            aipc_set_meta($post_id, [
                'anbieter' => $anbieter_id,
                'aipc_source_content_id' => $source_content_id,
                'aipc_source_provider_id' => $source_provider_id,
                'aipc_source_platform' => 'ai-publishing',
            ]);

            return new WP_REST_Response(['id' => $post_id, 'created' => $created], 200);
        },
    ]);
});

/**
 * Links a provider to a real WordPress user, by email, so that person can
 * log in (midrange.de/login-2/) and manage their own profile - the same
 * mechanism every pre-existing real provider already uses. Finds the user
 * if one already exists for that email, otherwise creates one. Never
 * grants anything beyond that one provider's anbieter_user link - this is
 * a deliberate, admin-triggered action on the AI Publishing side, not
 * something that runs automatically.
 */
add_action('rest_api_init', function () {
    register_rest_route('aipc/v1', '/anbieter/(?P<id>\d+)/link-user', [
        'methods' => 'POST',
        'permission_callback' => function () {
            return current_user_can('edit_users') || current_user_can('create_users');
        },
        'callback' => function (WP_REST_Request $request) {
            $post_id = (int) $request->get_param('id');
            $post = get_post($post_id);
            if (!$post || $post->post_type !== 'anbieter') {
                return new WP_Error('aipc_not_found', 'Provider not found.', ['status' => 404]);
            }

            $data = $request->get_json_params();
            $email = sanitize_email($data['email'] ?? '');
            if (empty($email) || !is_email($email)) {
                return new WP_Error('aipc_invalid_email', 'A valid email is required.', ['status' => 400]);
            }

            $user = get_user_by('email', $email);
            $created = false;
            $reset_url = null;

            // A profile that already belongs to someone else is never silently handed to another person.
            $current_owner = (int) get_post_meta($post_id, 'anbieter_user', true);
            if ($current_owner && (!$user || (int) $user->ID !== $current_owner) && get_user_by('id', $current_owner)) {
                return new WP_Error('aipc_already_linked', 'This profile already belongs to another user.', ['status' => 409]);
            }

            if (!$user) {
                $username = sanitize_user(current(explode('@', $email)), true);
                if (username_exists($username)) {
                    $username = $username . '-' . wp_generate_password(4, false, false);
                }

                $user_id = wp_create_user($username, wp_generate_password(24, true, true), $email);
                if (is_wp_error($user_id)) {
                    return new WP_Error('aipc_user_create_failed', $user_id->get_error_message(), ['status' => 500]);
                }

                $user = get_user_by('id', $user_id);
                // Deliberately minimal by default - the real provider role
                // this site actually uses was not confirmed; raise it here
                // once known instead of guessing a more privileged role.
                $user->set_role('subscriber');

                // This site's own mailer (Microsoft 365) is not reliable, so we
                // don't rely on wp_new_user_notification() to deliver anything.
                // Instead we hand back a standard WP password-reset link and let
                // the AI Publishing backend email it itself (via Resend).
                $reset_key = get_password_reset_key($user);
                if (!is_wp_error($reset_key)) {
                    $reset_url = network_site_url(
                        "wp-login.php?action=rp&key={$reset_key}&login=" . rawurlencode($user->user_login),
                        'login'
                    );
                }

                $created = true;
            }

            update_post_meta($post_id, 'anbieter_user', $user->ID);
            wp_update_post(['ID' => $post_id, 'post_author' => $user->ID]);

            // The real /anbieter-dashboard/ shortcode resolves "my profile" once, by the
            // anbieter_user meta, then caches the result forever in this user meta key - it
            // never re-checks after that. Without setting it here too, a user who visited the
            // dashboard even once before being linked (e.g. it auto-created a blank draft for
            // them) keeps seeing that stale blank draft forever, no matter what we link afterward.
            update_user_meta($user->ID, '_anbieter_profile_id', $post_id);

            return new WP_REST_Response([
                'userId' => $user->ID,
                'created' => $created,
                'email' => $email,
                'resetUrl' => $reset_url,
            ], 200);
        },
    ]);
});

// The private MIDRANGE preview page (added in 1.12.0). Kept in its own file; nothing above depends on it.
require_once __DIR__ . '/includes/preview.php';

// The MIDRANGE account screen for invited company contacts (added in 1.14.0). Needs the preview file above for the API address helper.
require_once __DIR__ . '/includes/invite.php';
