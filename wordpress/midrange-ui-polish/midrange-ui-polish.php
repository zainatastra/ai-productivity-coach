<?php
/**
 * Plugin Name: MIDRANGE UI Polish
 * Description: Visual refinements for the MIDRANGE site. Loads its CSS from a GitHub repository, so design changes go live by pushing to GitHub. CSS only, no content or data changes. Deactivate to return to the old look.
 * Version: 0.4.1
 * Author: AI Publishing
 * Text Domain: midrange-ui-polish
 */

if (!defined('ABSPATH')) {
    exit;
}

define('MRUP_VERSION', '0.4.1');
define('MRUP_DIR', plugin_dir_path(__FILE__));
define('MRUP_OPT', 'mrup_settings');     // repo, branch, path, token, minutes
define('MRUP_CSS', 'mrup_remote_css');   // last good CSS from GitHub
define('MRUP_STATE', 'mrup_state');      // last fetch result
define('MRUP_CRON', 'mrup_refresh_css');

/* ------------------------------------------------------------------
   Settings helpers
   ------------------------------------------------------------------ */

function mrup_settings() {
    return wp_parse_args(get_option(MRUP_OPT, []), [
        'repo'    => '',          // owner/name
        'branch'  => 'main',
        'path'    => 'polish.css',
        'token'   => '',          // optional, only for a private repo
        'minutes' => 5,
    ]);
}

/* ------------------------------------------------------------------
   Fetch the CSS from GitHub. Returns [bool ok, string message].
   Only a valid answer replaces the stored CSS, so a GitHub outage or a
   broken file never removes the styling.
   ------------------------------------------------------------------ */

function mrup_fetch() {
    $s = mrup_settings();
    $repo   = trim($s['repo']);
    $branch = trim($s['branch']);
    $path   = ltrim(trim($s['path']), '/');

    if ($repo === '') {
        return mrup_state(false, 'Kein GitHub-Repository eingestellt. Es wird das mitgelieferte CSS verwendet.');
    }
    if (!preg_match('#^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$#', $repo)
        || !preg_match('#^[A-Za-z0-9_./-]+$#', $branch)
        || !preg_match('#^[A-Za-z0-9_./-]+$#', $path)
        || strpos($path, '..') !== false) {
        return mrup_state(false, 'Repository, Branch oder Pfad enthalten ungültige Zeichen.');
    }

    $headers = ['User-Agent' => 'midrange-ui-polish'];
    if ($s['token'] !== '') {
        // Private repo: GitHub API, returns the raw file
        $url = 'https://api.github.com/repos/' . $repo . '/contents/' . $path . '?ref=' . rawurlencode($branch);
        $headers['Authorization'] = 'Bearer ' . $s['token'];
        $headers['Accept']        = 'application/vnd.github.raw';
    } else {
        $url = 'https://raw.githubusercontent.com/' . $repo . '/' . $branch . '/' . $path;
    }

    $res = wp_remote_get($url, ['timeout' => 10, 'headers' => $headers]);
    if (is_wp_error($res)) {
        return mrup_state(false, 'GitHub nicht erreichbar: ' . $res->get_error_message());
    }
    $code = (int) wp_remote_retrieve_response_code($res);
    if ($code !== 200) {
        return mrup_state(false, 'GitHub antwortete mit HTTP ' . $code . ' (Repository, Branch, Pfad oder Token prüfen).');
    }

    $css = (string) wp_remote_retrieve_body($res);
    if (trim($css) === '') {
        return mrup_state(false, 'Die CSS-Datei auf GitHub ist leer. Das vorherige CSS bleibt aktiv.');
    }
    if (strlen($css) > 400000) {
        return mrup_state(false, 'Die CSS-Datei ist zu gross (über 400 KB). Das vorherige CSS bleibt aktiv.');
    }
    // The CSS is printed inside a <style> tag: refuse anything that could break out of it
    if (preg_match('#</style|<script|<\?php#i', $css)) {
        return mrup_state(false, 'Die CSS-Datei enthält unzulässigen Inhalt. Das vorherige CSS bleibt aktiv.');
    }

    update_option(MRUP_CSS, $css, false);
    return mrup_state(true, 'CSS von GitHub geladen (' . number_format_i18n(strlen($css)) . ' Bytes).', $css);
}

function mrup_state($ok, $msg, $css = null) {
    $prev = get_option(MRUP_STATE, []);
    update_option(MRUP_STATE, [
        'time'    => time(),
        'ok'      => $ok,
        'message' => $msg,
        // keep the time of the last success even after a failed attempt
        'last_ok' => $ok ? time() : (isset($prev['last_ok']) ? $prev['last_ok'] : 0),
        'hash'    => $css !== null ? substr(md5($css), 0, 8) : (isset($prev['hash']) ? $prev['hash'] : ''),
    ], false);
    return [$ok, $msg];
}

/* ------------------------------------------------------------------
   Automatic refresh with WP-Cron (every N minutes, default 5)
   ------------------------------------------------------------------ */

add_filter('cron_schedules', function ($schedules) {
    $m = max(1, (int) mrup_settings()['minutes']);
    $schedules['mrup_interval'] = ['interval' => $m * 60, 'display' => 'MIDRANGE UI Polish: CSS prüfen'];
    return $schedules;
});

add_action('init', function () {
    if (!wp_next_scheduled(MRUP_CRON)) {
        wp_schedule_event(time() + 60, 'mrup_interval', MRUP_CRON);
    }
});

add_action(MRUP_CRON, 'mrup_fetch');

register_deactivation_hook(__FILE__, function () {
    wp_clear_scheduled_hook(MRUP_CRON);
});

/* ------------------------------------------------------------------
   Print the CSS in the page head, after the theme styles.
   GitHub CSS if there is one, otherwise the CSS bundled in the plugin.
   ------------------------------------------------------------------ */

add_action('wp_head', function () {
    $css = (string) get_option(MRUP_CSS, '');
    if ($css === '') {
        $file = MRUP_DIR . 'assets/polish.css';
        $css  = file_exists($file) ? (string) file_get_contents($file) : '';
    }
    if ($css === '') {
        return;
    }
    echo "<style id=\"midrange-ui-polish\">\n" . $css . "\n</style>\n"; // phpcs:ignore WordPress.Security.EscapeOutput
}, 999);

/* ------------------------------------------------------------------
   Admin page: Settings > MIDRANGE UI Polish
   ------------------------------------------------------------------ */

add_action('admin_menu', function () {
    add_options_page('MIDRANGE UI Polish', 'MIDRANGE UI Polish', 'manage_options', 'midrange-ui-polish', 'mrup_render_page');
});

add_action('admin_post_mrup_save', function () {
    if (!current_user_can('manage_options')) {
        wp_die('Keine Berechtigung.');
    }
    check_admin_referer('mrup_save');
    $old = mrup_settings();
    $in  = wp_unslash($_POST);

    $token = isset($in['token']) ? trim($in['token']) : '';
    if (!empty($in['clear_token'])) {
        $token = '';
    } elseif ($token === '') {
        $token = $old['token']; // empty field = keep the saved token
    }

    update_option(MRUP_OPT, [
        'repo'    => isset($in['repo']) ? trim(sanitize_text_field($in['repo'])) : '',
        'branch'  => isset($in['branch']) && trim($in['branch']) !== '' ? trim(sanitize_text_field($in['branch'])) : 'main',
        'path'    => isset($in['path']) && trim($in['path']) !== '' ? trim(sanitize_text_field($in['path'])) : 'polish.css',
        'token'   => sanitize_text_field($token),
        'minutes' => max(1, min(1440, (int) ($in['minutes'] ?? 5))),
    ], false);

    // Apply the new interval and load the CSS right away
    wp_clear_scheduled_hook(MRUP_CRON);
    wp_schedule_event(time() + 60, 'mrup_interval', MRUP_CRON);
    mrup_fetch();

    wp_safe_redirect(admin_url('options-general.php?page=midrange-ui-polish&saved=1'));
    exit;
});

add_action('admin_post_mrup_refresh', function () {
    if (!current_user_can('manage_options')) {
        wp_die('Keine Berechtigung.');
    }
    check_admin_referer('mrup_refresh');
    mrup_fetch();
    wp_safe_redirect(admin_url('options-general.php?page=midrange-ui-polish&refreshed=1'));
    exit;
});

function mrup_render_page() {
    if (!current_user_can('manage_options')) {
        return;
    }
    $s     = mrup_settings();
    $state = get_option(MRUP_STATE, []);
    $has   = (string) get_option(MRUP_CSS, '') !== '';
    $fmt   = function ($t) {
        return $t ? esc_html(wp_date('d.m.Y H:i:s', $t)) : '–';
    };
    ?>
    <div class="wrap">
        <h1>MIDRANGE UI Polish</h1>

        <?php if (!empty($_GET['saved'])) : ?>
            <div class="notice notice-success is-dismissible"><p>Einstellungen gespeichert.</p></div>
        <?php elseif (!empty($_GET['refreshed'])) : ?>
            <div class="notice notice-info is-dismissible"><p>Die CSS-Datei wurde neu abgerufen.</p></div>
        <?php endif; ?>

        <h2>Status</h2>
        <table class="widefat striped" style="max-width:720px">
            <tr><td><strong>Aktives CSS</strong></td>
                <td><?php echo $has ? 'Von GitHub (Version ' . esc_html($state['hash'] ?? '') . ')' : 'Mitgeliefertes CSS (Fallback)'; ?></td></tr>
            <tr><td><strong>Letzter Versuch</strong></td>
                <td><?php echo $fmt($state['time'] ?? 0); ?> –
                    <span style="color:<?php echo !empty($state['ok']) ? '#1a7a32' : '#b4001d'; ?>">
                        <?php echo esc_html($state['message'] ?? 'Noch nicht abgerufen.'); ?></span></td></tr>
            <tr><td><strong>Letzter Erfolg</strong></td>
                <td><?php echo $fmt($state['last_ok'] ?? 0); ?></td></tr>
        </table>

        <form method="post" action="<?php echo esc_url(admin_url('admin-post.php')); ?>" style="margin-top:16px">
            <input type="hidden" name="action" value="mrup_refresh">
            <?php wp_nonce_field('mrup_refresh'); ?>
            <?php submit_button('Jetzt aktualisieren', 'primary', 'submit', false); ?>
        </form>

        <h2>GitHub-Quelle</h2>
        <form method="post" action="<?php echo esc_url(admin_url('admin-post.php')); ?>">
            <input type="hidden" name="action" value="mrup_save">
            <?php wp_nonce_field('mrup_save'); ?>
            <table class="form-table" role="presentation">
                <tr><th><label for="mrup_repo">Repository</label></th>
                    <td><input id="mrup_repo" name="repo" type="text" class="regular-text" placeholder="besitzer/repo-name" value="<?php echo esc_attr($s['repo']); ?>">
                        <p class="description">Zum Beispiel <code>meinkonto/midrange-ui-css</code></p></td></tr>
                <tr><th><label for="mrup_branch">Branch</label></th>
                    <td><input id="mrup_branch" name="branch" type="text" class="regular-text" value="<?php echo esc_attr($s['branch']); ?>">
                        <p class="description">Staging: <code>main</code>. Live-Seite: <code>release</code> (so geht eine Änderung erst nach Ihrer Freigabe live).</p></td></tr>
                <tr><th><label for="mrup_path">Dateipfad</label></th>
                    <td><input id="mrup_path" name="path" type="text" class="regular-text" value="<?php echo esc_attr($s['path']); ?>"></td></tr>
                <tr><th><label for="mrup_minutes">Prüfen alle (Minuten)</label></th>
                    <td><input id="mrup_minutes" name="minutes" type="number" min="1" max="1440" value="<?php echo esc_attr((int) $s['minutes']); ?>" class="small-text">
                        <p class="description">GitHub zwischenspeichert Dateien etwa 5 Minuten, kürzere Werte bringen daher wenig.</p></td></tr>
                <tr><th><label for="mrup_token">GitHub-Token (optional)</label></th>
                    <td><input id="mrup_token" name="token" type="password" class="regular-text" autocomplete="new-password"
                               placeholder="<?php echo $s['token'] !== '' ? 'Token gespeichert (leer lassen zum Behalten)' : 'Nur für ein privates Repository'; ?>">
                        <?php if ($s['token'] !== '') : ?>
                            <label style="margin-left:8px"><input type="checkbox" name="clear_token" value="1"> Token entfernen</label>
                        <?php endif; ?>
                        <p class="description">Nur bei privatem Repository. Verwenden Sie ein Token mit reinem Lesezugriff auf dieses eine Repository.</p></td></tr>
            </table>
            <?php submit_button('Speichern und abrufen'); ?>
        </form>
    </div>
    <?php
}

/* ------------------------------------------------------------------
   German heading on the login card (front end only, exact match only)
   ------------------------------------------------------------------ */

add_filter('gettext', function ($translated, $original) {
    if (!is_admin() && $original === 'Log In' && $translated === 'Log In') {
        return 'Anmelden';
    }
    return $translated;
}, 30, 2);

/* ------------------------------------------------------------------
   Header button: when someone is logged in, "Login" becomes "Logout".
   The theme prints a fixed link to the login page. This swaps its text
   and its address (a real WordPress logout link, back to the home page).
   Logged-in visitors only, header and mobile menu only.
   ------------------------------------------------------------------ */

add_action('wp_footer', function () {
    if (!is_user_logged_in()) {
        return;
    }
    $logout = add_query_arg('mrup_logout', '1', home_url('/'));
    $user = wp_get_current_user();
    $texts = [
        'title'   => 'Abmelden?',
        'text'    => 'Möchten Sie sich wirklich von MIDRANGE abmelden?',
        'user'    => $user && $user->exists() ? 'Angemeldet als ' . $user->display_name : '',
        'cancel'  => 'Abbrechen',
        'confirm' => 'Ja, abmelden',
        'busy'    => 'Wird abgemeldet …',
    ];
    ?>
    <script id="mrup-logout">
    (function () {
        var url = <?php echo wp_json_encode($logout); ?>;
        var label = 'Logout';
        var scope = '.smart-head a, .smart-head-mobile a, .off-canvas a, .mobile-menu a, .navigation-wrap a';
        function isLogin(a) {
            try {
                var p = new URL(a.getAttribute('href') || '', location.href);
                if (p.origin !== location.origin) return false;
                return /^\/login-2\/?$/.test(p.pathname) ||
                       (/^\/wp-login\.php$/.test(p.pathname) && !p.search);
            } catch (e) { return false; }
        }
        function setText(a) {
            var done = false;
            var walker = document.createTreeWalker(a, NodeFilter.SHOW_TEXT);
            var nodes = [], n;
            while ((n = walker.nextNode())) { if (n.nodeValue.trim() !== '') nodes.push(n); }
            nodes.forEach(function (t) {
                if (!done) { t.nodeValue = label; done = true; } else { t.nodeValue = ''; }
            });
            if (!done) a.textContent = label;
        }
        document.querySelectorAll(scope).forEach(function (a) {
            if (!isLogin(a)) return;
            a.setAttribute('href', url);
            a.setAttribute('title', label);
            a.classList.add('mrup-logout');
            setText(a);
            a.addEventListener('click', function (e) {
                if (e.ctrlKey || e.metaKey || e.shiftKey || e.button === 1) return;
                e.preventDefault();
                openModal(a);
            });
        });

        /* ---------- Confirmation modal (styles live in polish.css) ---------- */
        var T = <?php echo wp_json_encode($texts); ?>;
        var modal, cancelBtn, okBtn, lastFocus;

        function build() {
            modal = document.createElement('div');
            modal.className = 'mrup-modal';
            modal.setAttribute('role', 'dialog');
            modal.setAttribute('aria-modal', 'true');
            modal.setAttribute('aria-labelledby', 'mrup-modal-title');
            modal.innerHTML =
                '<div class="mrup-modal__backdrop" data-close></div>' +
                '<div class="mrup-modal__dialog">' +
                  '<div class="mrup-modal__icon" aria-hidden="true">' +
                    '<svg viewBox="0 0 24 24" width="30" height="30" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">' +
                    '<path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><polyline points="16 17 21 12 16 7"/><line x1="21" y1="12" x2="9" y2="12"/></svg>' +
                  '</div>' +
                  '<h2 id="mrup-modal-title" class="mrup-modal__title"></h2>' +
                  '<p class="mrup-modal__text"></p>' +
                  '<p class="mrup-modal__user"></p>' +
                  '<div class="mrup-modal__actions">' +
                    '<button type="button" class="mrup-modal__btn mrup-modal__btn--ghost" data-close></button>' +
                    '<a class="mrup-modal__btn mrup-modal__btn--primary"></a>' +
                  '</div>' +
                '</div>';
            document.body.appendChild(modal);
            modal.querySelector('.mrup-modal__title').textContent = T.title;
            modal.querySelector('.mrup-modal__text').textContent = T.text;
            var u = modal.querySelector('.mrup-modal__user');
            if (T.user) { u.textContent = T.user; } else { u.style.display = 'none'; }
            cancelBtn = modal.querySelector('.mrup-modal__btn--ghost');
            okBtn = modal.querySelector('.mrup-modal__btn--primary');
            cancelBtn.textContent = T.cancel;
            okBtn.textContent = T.confirm;
            modal.addEventListener('click', function (e) {
                if (e.target.hasAttribute('data-close')) closeModal();
            });
            okBtn.addEventListener('click', function () {
                okBtn.textContent = T.busy;
                okBtn.classList.add('is-busy');
            });
        }

        function onKey(e) {
            if (e.key === 'Escape') { closeModal(); return; }
            if (e.key === 'Tab') {
                var first = cancelBtn, last = okBtn;
                if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
                else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
            }
        }

        function openModal(link) {
            if (!modal) build();
            okBtn.setAttribute('href', link.getAttribute('href'));
            okBtn.textContent = T.confirm;
            okBtn.classList.remove('is-busy');
            lastFocus = document.activeElement;
            document.documentElement.classList.add('mrup-modal-open');
            modal.classList.add('is-open');
            document.addEventListener('keydown', onKey);
            setTimeout(function () { cancelBtn.focus(); }, 30);
        }

        function closeModal() {
            if (!modal) return;
            modal.classList.remove('is-open');
            document.documentElement.classList.remove('mrup-modal-open');
            document.removeEventListener('keydown', onKey);
            if (lastFocus && lastFocus.focus) lastFocus.focus();
        }
    })();
    </script>
    <?php
}, 99);

/**
 * Logout handler for the header button. The standard WordPress logout link
 * carries a one-time code that goes stale on cached pages, which showed the
 * "Do you really want to log out?" screen. This link has no code and
 * always works, then sends the visitor to the home page.
 */
add_action('init', function () {
    if (!isset($_GET['mrup_logout']) || !is_user_logged_in()) {
        return;
    }
    nocache_headers();
    wp_logout(); // the child theme also redirects to the home page on logout
    wp_safe_redirect(home_url('/'));
    exit;
}, 1);

/* ------------------------------------------------------------------
   After logging in at /login-2/, send the user to the provider dashboard.
   Runs after the theme's and Paid Memberships Pro's own login redirects.
   Only applies when the login started on /login-2/. A login that was meant
   to continue to another page keeps its target. Pure members (no provider
   account) are left alone because they have no dashboard.
   ------------------------------------------------------------------ */

add_filter('login_redirect', function ($redirect_to, $requested, $user) {
    if (!($user instanceof WP_User) || is_wp_error($user)) {
        return $redirect_to;
    }

    $is_login_page = function ($url) {
        $path = wp_parse_url((string) $url, PHP_URL_PATH);
        return is_string($path) && preg_match('#^/login-2/?$#', $path);
    };

    $referer = isset($_SERVER['HTTP_REFERER']) ? wp_unslash($_SERVER['HTTP_REFERER']) : '';
    $from_login_page = $is_login_page($requested) || $is_login_page($redirect_to) || $is_login_page($referer);

    // A real target other than the login page or the home page: keep it
    $req_path = wp_parse_url((string) $requested, PHP_URL_PATH);
    $has_other_target = $requested !== '' && is_string($req_path) && $req_path !== '/' && !$is_login_page($requested);

    if (!$from_login_page || $has_other_target) {
        return $redirect_to;
    }

    $roles = (array) $user->roles;
    if (in_array('member', $roles, true) && !in_array('anbieter', $roles, true) && !in_array('administrator', $roles, true)) {
        return $redirect_to;
    }

    return home_url('/anbieter-dashboard/');
}, 9999, 3);

/* ------------------------------------------------------------------
   Provider profile pages (/anbieter/...)
   The page is an Elementor template. This adds what the template does not
   have, taken from the provider's own fields: info chips under the name
   (categories, address, phone, e-mail), item counts on the tabs, and the
   title plus side boxes on the "Über uns" tab. All styling is in polish.css.
   ------------------------------------------------------------------ */

add_action('wp_footer', function () {
    if (!is_singular('anbieter')) {
        return;
    }
    $id = (int) get_queried_object_id();
    if (!$id) {
        return;
    }

    $field = function ($key) use ($id) {
        $v = function_exists('get_field') ? get_field($key, $id) : get_post_meta($id, $key, true);
        if (is_array($v)) {
            $v = isset($v['url']) ? $v['url'] : '';
        }
        return trim((string) $v);
    };

    $name    = wp_specialchars_decode(get_the_title($id), ENT_QUOTES);
    $address = wp_specialchars_decode(preg_replace('/\s*[\r\n]+\s*/', ', ', trim(wp_strip_all_tags($field('anbieter_anschrift')))), ENT_QUOTES);
    $phone   = $field('anbieter_telefon');
    $email   = $field('anbieter-email');
    $web     = $field('anbieter_webseite');

    // Info chips
    $chips = [];
    $terms = get_the_terms($id, 'anbieter_kategorie');
    if ($terms && !is_wp_error($terms)) {
        foreach ($terms as $t) {
            $chips[] = ['type' => 'tag', 'label' => wp_specialchars_decode($t->name, ENT_QUOTES), 'href' => ''];
        }
    }
    if ($address !== '') {
        $chips[] = ['type' => 'pin', 'label' => $address, 'href' => ''];
    }
    if ($phone !== '') {
        $chips[] = ['type' => 'phone', 'label' => $phone, 'href' => 'tel:' . preg_replace('/[^0-9+]/', '', $phone)];
    }
    if ($email !== '') {
        $chips[] = ['type' => 'mail', 'label' => $email, 'href' => 'mailto:' . $email];
    }

    // Tab counts, in the order of the tab buttons:
    // Über Uns, Beiträge, Whitepaper, Produkte, Ansprechpartner, Kalender, Webinar, Events
    $count = function ($post_type, $value, $like = false) {
        $q = new WP_Query([
            'post_type'      => $post_type,
            'post_status'    => 'publish',
            'posts_per_page' => 1,
            'fields'         => 'ids',
            'meta_key'       => 'anbieter',
            'meta_value'     => $value,
            'meta_compare'   => $like ? 'LIKE' : '=',
        ]);
        return (int) $q->found_posts;
    };
    $has = function ($tab) use ($id) {
        return function_exists('anbieter_tab_has_content') && anbieter_tab_has_content($id, $tab) ? 1 : 0;
    };
    $counts = [
        null,
        $count('post', '"' . $id . '"', true),
        $count('whitepaper', $id),
        $count('produkt', $id),
        $has('ansprechpartner'),
        $has('kalender'),
        $count('webinar', $id),
        $count('event', $id),
    ];

    // Side boxes on the "Über uns" tab
    $aside = [];
    if ($address !== '') {
        $aside[] = ['title' => 'Hauptsitz', 'lines' => [['label' => $address, 'href' => '', 'type' => 'pin']]];
    }
    $contact = [];
    if ($phone !== '') {
        $contact[] = ['label' => $phone, 'href' => 'tel:' . preg_replace('/[^0-9+]/', '', $phone), 'type' => 'phone'];
    }
    if ($email !== '') {
        $contact[] = ['label' => $email, 'href' => 'mailto:' . $email, 'type' => 'mail'];
    }
    if ($web !== '') {
        $host = wp_parse_url($web, PHP_URL_HOST);
        $contact[] = ['label' => $host ? preg_replace('/^www\./', '', $host) : $web, 'href' => esc_url_raw($web), 'type' => 'globe'];
    }
    if ($contact) {
        $aside[] = ['title' => 'Kontakt', 'lines' => $contact];
    }

    $data = [
        'chips'      => $chips,
        'counts'     => $counts,
        'aside'      => $aside,
        'aboutTitle' => 'Über ' . $name,
    ];
    ?>
    <script id="mrup-profile">
    (function () {
        if (document.querySelector('.mrup-chips')) return;
        var D = <?php echo wp_json_encode($data); ?>;
        var ICON = {
            tag:   '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M20.6 13.4 13.4 20.6a2 2 0 0 1-2.8 0L3 13V3h10l7.6 7.6a2 2 0 0 1 0 2.8z"/><circle cx="7.5" cy="7.5" r="1.2"/></svg>',
            pin:   '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M12 21s7-6.2 7-11.5A7 7 0 0 0 5 9.5C5 14.8 12 21 12 21z"/><circle cx="12" cy="9.5" r="2.5"/></svg>',
            phone: '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M22 16.9v3a2 2 0 0 1-2.2 2 19.8 19.8 0 0 1-8.6-3.1 19.5 19.5 0 0 1-6-6A19.8 19.8 0 0 1 2.1 4.2 2 2 0 0 1 4.1 2h3a2 2 0 0 1 2 1.7c.1.9.4 1.8.7 2.7a2 2 0 0 1-.5 2.1L8.1 9.8a16 16 0 0 0 6 6l1.3-1.3a2 2 0 0 1 2.1-.4c.9.3 1.8.6 2.7.7a2 2 0 0 1 1.7 2z"/></svg>',
            mail:  '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="5" width="18" height="14" rx="2"/><path d="m3 7 9 6 9-6"/></svg>'
        };
        function svg(path) {
            return '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">' + path + '</svg>';
        }
        ICON.globe = svg('<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18"/>');
        var TABICON = [
            svg('<path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8z"/><path d="M14 3v5h5M9 13h6M9 17h6"/>'),
            svg('<path d="M4 5h13a1 1 0 0 1 1 1v13H6a2 2 0 0 1-2-2z"/><path d="M18 9h2v8a2 2 0 0 1-2 2M8 9h6M8 13h6"/>'),
            svg('<path d="M4 5a2 2 0 0 1 2-2h13v16H6a2 2 0 0 0-2 2z"/><path d="M4 19V5"/>'),
            svg('<path d="M21 8 12 3 3 8v8l9 5 9-5z"/><path d="m3 8 9 5 9-5M12 13v8"/>'),
            svg('<circle cx="9" cy="8" r="3.5"/><path d="M2.5 20a6.5 6.5 0 0 1 13 0"/><path d="M16 4.5a3.5 3.5 0 0 1 0 7M18 14.5a6.5 6.5 0 0 1 3.5 5.5"/>'),
            svg('<rect x="3" y="5" width="18" height="16" rx="2"/><path d="M3 10h18M8 3v4M16 3v4"/>'),
            svg('<rect x="2" y="6" width="14" height="12" rx="2"/><path d="m16 10 6-3v10l-6-3"/>'),
            svg('<path d="M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8z"/>')
        ];
        function el(tag, cls, text) {
            var e = document.createElement(tag);
            if (cls) e.className = cls;
            if (text !== undefined) e.textContent = text;
            return e;
        }

        // 1. Info chips under the name
        var head = document.querySelector('.elementor-element-87fb745 > .elementor-container');
        if (head && D.chips.length) {
            var wrap = el('div', 'mrup-chips');
            D.chips.forEach(function (c) {
                var n = c.href ? el('a', 'mrup-chip') : el('span', 'mrup-chip');
                if (c.href) n.setAttribute('href', c.href);
                var ic = el('span', 'mrup-chip__icon');
                ic.innerHTML = ICON[c.type] || '';
                n.appendChild(ic);
                n.appendChild(el('span', 'mrup-chip__label', c.label));
                wrap.appendChild(n);
            });
            head.appendChild(wrap);
        }

        // 2. Counts on the tabs
        var tabs = document.querySelectorAll('.anbieter-tabs-nav .anbieter-tab');
        tabs.forEach(function (t, i) {
            if (TABICON[i]) {
                var ti = el('span', 'mrup-tab-ico');
                ti.innerHTML = TABICON[i];
                t.insertBefore(ti, t.firstChild);
            }
            var n = D.counts[i];
            if (n !== null && n !== undefined) t.appendChild(el('span', 'mrup-count', String(n)));
        });

        // 3. "Über uns": title and side boxes
        var about = document.querySelector('#anbieter-about .elementor-widget-wrap');
        if (about) {
            about.insertBefore(el('h2', 'mrup-about-title', D.aboutTitle), about.firstChild);
            if (D.aside.length) {
                var aside = el('aside', 'mrup-aside');
                D.aside.forEach(function (b) {
                    var box = el('div', 'mrup-box');
                    box.appendChild(el('h4', 'mrup-box__title', b.title));
                    b.lines.forEach(function (l) {
                        var row = el('div', 'mrup-box__row');
                        var ic = el('span', 'mrup-ico');
                        ic.innerHTML = ICON[l.type] || '';
                        var n = l.href ? el('a', 'mrup-box__line', l.label) : el('span', 'mrup-box__line', l.label);
                        if (l.href) n.setAttribute('href', l.href);
                        row.appendChild(ic);
                        row.appendChild(n);
                        box.appendChild(row);
                    });
                    aside.appendChild(box);
                });
                about.appendChild(aside);
                about.classList.add('has-aside');
            }
        }
    })();
    </script>
    <?php
}, 98);
