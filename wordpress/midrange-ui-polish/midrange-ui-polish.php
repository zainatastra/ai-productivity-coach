<?php
/**
 * Plugin Name: MIDRANGE UI Polish
 * Description: Visual refinements for the MIDRANGE site. Loads its CSS from a GitHub repository, so design changes go live by pushing to GitHub. CSS only, no content or data changes. Deactivate to return to the old look.
 * Version: 0.3.5
 * Author: AI Publishing
 * Text Domain: midrange-ui-polish
 */

if (!defined('ABSPATH')) {
    exit;
}

define('MRUP_VERSION', '0.3.5');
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
   Provider profile pages (/anbieter/...): tag the banner image.
   The page is built with Elementor, so the banner has no stable class.
   This finds the largest image in the page body (outside header, footer
   and menus) and gives it the class "mrup-hero", which polish.css styles.
   ------------------------------------------------------------------ */

add_action('wp_footer', function () {
    if (!is_singular('anbieter')) {
        return;
    }
    ?>
    <script id="mrup-hero">
    (function () {
        function tag() {
            var root = document.querySelector('.main-wrap') || document.body;
            var best = null, bestW = 0;
            root.querySelectorAll('img').forEach(function (img) {
                if (img.closest('header, .smart-head, .smart-head-mobile, footer, .site-footer, .off-canvas, #wpadminbar, .mrup-modal')) return;
                var w = img.getBoundingClientRect().width;
                if (w > bestW) { bestW = w; best = img; }
            });
            if (!best || bestW < 600) return;
            best.classList.add('mrup-hero');
            var wrap = best.closest('.elementor-widget-image, .elementor-widget-container, figure') || best.parentElement;
            if (wrap) wrap.classList.add('mrup-hero-wrap');
        }
        if (document.readyState === 'complete') { tag(); }
        else { window.addEventListener('load', tag); }
    })();
    </script>
    <?php
}, 98);
