<?php
/**
 * MIDRANGE account screen for invited company contacts (added in 1.13.0).
 *
 * The invitation email for MIDRANGE points to  /ai-einladung/?token=...  on this site. The visitor enters their
 * full name and a password, the e-mail address comes from the invitation and cannot be changed. Then:
 *   1. the AI Publishing server creates the account for the review tool (same e-mail and password),
 *   2. this site creates the MIDRANGE account, links it to the company's provider profile and logs the person in,
 *   3. the person lands on /anbieter-dashboard/.
 *
 * Everything the visitor sees is rendered here, inside the site's own header and footer. Nothing is stored except
 * the new WordPress user and the profile link (the same link "link-user" makes). The invitation token is only used
 * as a secret between the visitor and the AI Publishing server.
 */

if (!defined('ABSPATH')) {
    exit;
}

const AIPC_INVITE_PATH = 'ai-einladung';
const AIPC_INVITE_DASHBOARD = '/anbieter-dashboard/';
const AIPC_INVITE_LOGIN = '/login-2/';

/* ------------------------------------------------------------------ texts */

function aipc_inv_t($key, $lang)
{
    static $t = [
        'title'        => ['de' => 'Konto erstellen', 'en' => 'Create your account'],
        'intro'        => ['de' => 'Sie wurden eingeladen, KI-erstellte Inhalte für %s zu prüfen. Legen Sie jetzt Ihr MIDRANGE-Konto an.', 'en' => 'You were invited to review AI-created content for %s. Create your MIDRANGE account now.'],
        'name'         => ['de' => 'Vollständiger Name', 'en' => 'Full name'],
        'email'        => ['de' => 'E-Mail-Adresse', 'en' => 'Email address'],
        'password'     => ['de' => 'Passwort', 'en' => 'Password'],
        'password2'    => ['de' => 'Passwort wiederholen', 'en' => 'Repeat password'],
        'hint'         => ['de' => 'Mindestens 10 Zeichen mit Buchstaben und Zahlen.', 'en' => 'At least 10 characters with letters and numbers.'],
        'show'         => ['de' => 'Anzeigen', 'en' => 'Show'],
        'hide'         => ['de' => 'Verbergen', 'en' => 'Hide'],
        'submit'       => ['de' => 'Konto erstellen', 'en' => 'Create account'],
        'have'         => ['de' => 'Sie haben schon ein Konto?', 'en' => 'Already have an account?'],
        'login'        => ['de' => 'Anmelden', 'en' => 'Sign in'],
        'err_name'     => ['de' => 'Bitte geben Sie Ihren vollständigen Namen ein.', 'en' => 'Please enter your full name.'],
        'err_match'    => ['de' => 'Die beiden Passwörter stimmen nicht überein.', 'en' => 'The two passwords do not match.'],
        'err_weak'     => ['de' => 'Das Passwort ist zu schwach. Verwenden Sie mindestens 10 Zeichen mit Buchstaben und Zahlen.', 'en' => 'The password is too weak. Use at least 10 characters with letters and numbers.'],
        'err_nonce'    => ['de' => 'Die Seite war zu lange geöffnet. Bitte versuchen Sie es erneut.', 'en' => 'The page was open too long. Please try again.'],
        'err_limit'    => ['de' => 'Zu viele Versuche. Bitte versuchen Sie es später erneut.', 'en' => 'Too many attempts. Please try again later.'],
        'err_generic'  => ['de' => 'Das Konto konnte nicht erstellt werden. Bitte versuchen Sie es später erneut.', 'en' => 'The account could not be created. Please try again later.'],
        'invalid_title' => ['de' => 'Einladung nicht mehr gültig', 'en' => 'Invitation no longer valid'],
        'invalid_help' => ['de' => 'Dieser Link wurde bereits verwendet, ist abgelaufen oder wurde zurückgezogen. Bitte wenden Sie sich an Ihre Kontaktperson, um eine neue Einladung zu erhalten.', 'en' => 'This link was already used, has expired or was withdrawn. Please ask your contact for a new invitation.'],
        'unavail_title' => ['de' => 'Vorübergehend nicht verfügbar', 'en' => 'Temporarily unavailable'],
        'unavail_help' => ['de' => 'Die Einladung kann gerade nicht geprüft werden. Bitte versuchen Sie es in ein paar Minuten erneut.', 'en' => 'The invitation cannot be checked right now. Please try again in a few minutes.'],
        'exists_title' => ['de' => 'Für diese E-Mail-Adresse gibt es bereits ein Konto', 'en' => 'An account already exists for this email address'],
        'exists_help'  => ['de' => 'Melden Sie sich mit Ihrem bestehenden Konto an, um die Einladung anzunehmen.', 'en' => 'Sign in with your existing account to accept the invitation.'],
        'exists_btn'   => ['de' => 'Anmelden und Einladung annehmen', 'en' => 'Sign in and accept the invitation'],
        'ex_title'     => ['de' => 'Willkommen zurück', 'en' => 'Welcome back'],
        'ex_intro'     => ['de' => 'Sie haben bereits ein Konto. Geben Sie Ihr Passwort ein, um die Einladung für %s anzunehmen.', 'en' => 'You already have an account. Enter your password to accept the invitation for %s.'],
        'ex_submit'    => ['de' => 'Einladung annehmen', 'en' => 'Accept invitation'],
        'err_wrong_pw' => ['de' => 'Das Passwort ist nicht korrekt.', 'en' => 'The password is not correct.'],
        'ex_newpw'     => ['de' => 'Neues MIDRANGE-Passwort', 'en' => 'New MIDRANGE password'],
        'ex_newpw_hint' => ['de' => 'Für Ihren Zugang auf MIDRANGE legen Sie ein eigenes Passwort fest (mindestens 10 Zeichen mit Buchstaben und Zahlen). Es ist unabhängig von Ihrem bisherigen Passwort.', 'en' => 'Choose a separate password for your MIDRANGE login (at least 10 characters with letters and numbers). It is independent of your current password.'],
        'forgot'       => ['de' => 'Passwort vergessen?', 'en' => 'Forgot your password?'],
        'wp_exists_title' => ['de' => 'Ihr Konto wurde erstellt', 'en' => 'Your account was created'],
        'wp_exists_help'  => ['de' => 'Für diese E-Mail-Adresse gibt es auf MIDRANGE bereits einen Zugang. Bitte melden Sie sich mit Ihren bisherigen MIDRANGE-Zugangsdaten an.', 'en' => 'This email address already has a MIDRANGE login. Please sign in with your existing MIDRANGE credentials.'],
        'no_profile_title' => ['de' => 'Ihr Konto wurde erstellt', 'en' => 'Your account was created'],
        'no_profile_help'  => ['de' => 'Ihr MIDRANGE-Profil ist noch nicht bereit. Sie können sich im Prüfbereich anmelden.', 'en' => 'Your MIDRANGE profile is not ready yet. You can sign in to the review area.'],
        'go_review'    => ['de' => 'Zum Prüfbereich', 'en' => 'Go to the review area'],
    ];

    $lang = $lang === 'en' ? 'en' : 'de';
    return isset($t[$key][$lang]) ? $t[$key][$lang] : $key;
}

/* ------------------------------------------------------------ server calls */

/** Calls the AI Publishing server with the shared key. Returns [http status (0 = unreachable), decoded body or null]. */
function aipc_inv_api($method, $path, $body = null)
{
    $api = function_exists('aipc_preview_clean_api_url')
        ? aipc_preview_clean_api_url(get_option(AIPC_OPTION_PREVIEW_API, defined('AIPC_DEFAULT_API') ? AIPC_DEFAULT_API : ''))
        : null;
    $key = (string) get_option(AIPC_OPTION_KEY);
    if ($api === null || $key === '') {
        return [0, null];
    }

    $args = [
        'timeout'     => 25,
        'redirection' => 0,
        'headers'     => ['X-API-Key' => $key, 'Accept' => 'application/json'],
    ];
    if ($method === 'POST') {
        $args['headers']['Content-Type'] = 'application/json';
        $args['body'] = wp_json_encode($body);
        $response = wp_remote_post($api . $path, $args);
    } else {
        $response = wp_remote_get($api . $path, $args);
    }

    if (is_wp_error($response)) {
        return [0, null];
    }

    $data = json_decode((string) wp_remote_retrieve_body($response), true);
    return [(int) wp_remote_retrieve_response_code($response), is_array($data) ? $data : null];
}

function aipc_inv_fetch_info($token)
{
    list($code, $data) = aipc_inv_api('GET', '/api/ai/invitations/midrange-info?token=' . rawurlencode($token));
    if ($code === 0 || $code >= 500 || $code === 404 || $code === 429) {
        return ['status' => 'unavailable'];
    }
    if ($code !== 200 || !is_array($data) || empty($data['valid'])) {
        return ['status' => 'invalid'];
    }
    return ['status' => 'ok', 'data' => $data];
}

/* ------------------------------------------------------------- request */

function aipc_inv_token_from_request()
{
    $path = (string) wp_parse_url(isset($_SERVER['REQUEST_URI']) ? wp_unslash($_SERVER['REQUEST_URI']) : '', PHP_URL_PATH);
    $base = rtrim((string) wp_parse_url(home_url('/'), PHP_URL_PATH), '/');
    if ($base !== '' && strpos($path, $base) === 0) {
        $path = substr($path, strlen($base));
    }
    if (!preg_match('#^/' . AIPC_INVITE_PATH . '/?$#', $path)) {
        return null;
    }

    $token = '';
    if (isset($_POST['token'])) {
        $token = (string) wp_unslash($_POST['token']);
    } elseif (isset($_GET['token'])) {
        $token = (string) wp_unslash($_GET['token']);
    }

    // The page itself exists even without a token (then it shows "not valid").
    return preg_match('/^[A-Za-z0-9._~-]{20,600}$/', $token) ? $token : '';
}

/* --------------------------------------------------- account on this site */

function aipc_inv_provider_post_id($provider_id)
{
    $ids = get_posts([
        'post_type'      => 'anbieter',
        'post_status'    => ['publish', 'pending', 'draft', 'private'],
        'meta_key'       => 'aipc_source_provider_id',
        'meta_value'     => $provider_id,
        'posts_per_page' => 1,
        'fields'         => 'ids',
    ]);
    return $ids ? (int) $ids[0] : 0;
}

function aipc_inv_link_user_to_post($post_id, $user_id)
{
    // The same three steps as the "link-user" action: see the comments there.
    update_post_meta($post_id, 'anbieter_user', $user_id);
    wp_update_post(['ID' => $post_id, 'post_author' => $user_id]);
    update_user_meta($user_id, '_anbieter_profile_id', $post_id);
}

/**
 * Creates the MIDRANGE account for the invited person and links it to the company's profile.
 * Returns ['state' => 'logged_in'|'existing_user'|'no_profile'|'error', 'user' => WP_User|null].
 */
function aipc_inv_create_account($provider_id, $email, $full_name, $password)
{
    $post_id = aipc_inv_provider_post_id($provider_id);
    if (!$post_id) {
        return ['state' => 'no_profile', 'user' => null];
    }

    $existing = get_user_by('email', $email);
    if ($existing) {
        // The invitation proves the address, but it must never change someone else's password or take over
        // a profile that already belongs to a different company.
        $other = (int) get_user_meta($existing->ID, '_anbieter_profile_id', true);
        if (!$other || $other === $post_id) {
            aipc_inv_link_user_to_post($post_id, $existing->ID);
        }
        return ['state' => 'existing_user', 'user' => null];
    }

    $login = sanitize_user(current(explode('@', $email)), true);
    if ($login === '' || username_exists($login)) {
        $login = ($login === '' ? 'anbieter' : $login) . '-' . wp_generate_password(4, false, false);
    }

    $parts = preg_split('/\s+/', trim($full_name), 2);
    $user_id = wp_insert_user([
        'user_login'   => $login,
        'user_pass'    => $password,
        'user_email'   => $email,
        'display_name' => $full_name,
        'nickname'     => $full_name,
        'first_name'   => isset($parts[0]) ? $parts[0] : '',
        'last_name'    => isset($parts[1]) ? $parts[1] : '',
        // The role the provider dashboard and the login redirect already use on this site.
        'role'         => get_role('anbieter') ? 'anbieter' : 'subscriber',
    ]);
    if (is_wp_error($user_id)) {
        return ['state' => 'error', 'user' => null];
    }

    aipc_inv_link_user_to_post($post_id, $user_id);

    return ['state' => 'logged_in', 'user' => get_user_by('id', $user_id)];
}

/* ---------------------------------------------------------------- output */

function aipc_inv_css()
{
    return '<style>
.aipc-inv{max-width:480px;margin:48px auto 80px;padding:0 16px;box-sizing:border-box}
.aipc-inv *{box-sizing:border-box}
.aipc-inv-card{position:relative;overflow:hidden;background:#fff;border:1px solid #e8e8e8;border-radius:28px;box-shadow:0 12px 36px rgba(0,0,0,.09);padding:40px 36px 34px}
.aipc-inv-card::before{content:"";position:absolute;left:0;right:0;top:0;height:4px;background:linear-gradient(90deg,#b4001d,#e0334d)}
.aipc-inv h1{margin:0 0 10px;font-size:1.7rem;line-height:1.2;font-weight:700;letter-spacing:-.3px;color:#1a1a1a}
.aipc-inv p.aipc-inv-intro{margin:0 0 24px;font-size:.95rem;line-height:1.55;color:#666}
.aipc-inv label{display:block;margin:0 0 8px;font-size:14px;font-weight:600;color:#1a1a1a}
.aipc-inv .aipc-inv-field{margin-bottom:18px}
.aipc-inv input[type=text],.aipc-inv input[type=email],.aipc-inv input[type=password]{width:100%;height:50px;padding:0 24px;font-size:16px;color:#1a1a1a;background:#f9f9f9;border:1px solid #d8d8d8;border-radius:999px;box-shadow:none;transition:border-color .18s,box-shadow .18s,background .18s}
.aipc-inv input:focus{outline:none;background:#fff;border-color:#b4001d;box-shadow:0 0 0 4px rgba(180,0,29,.12)}
.aipc-inv input[readonly]{color:#666;background:#f1f1f1;cursor:not-allowed}
.aipc-inv .aipc-inv-pw{position:relative}
.aipc-inv .aipc-inv-pw input{padding-right:92px}
.aipc-inv .aipc-inv-toggle{position:absolute;right:8px;top:50%;transform:translateY(-50%);height:34px;padding:0 14px;font-size:13px;font-weight:600;color:#b4001d;background:transparent;border:0;border-radius:999px;cursor:pointer}
.aipc-inv .aipc-inv-toggle:hover{background:#fdf2f4}
.aipc-inv .aipc-inv-help{margin:8px 4px 0;font-size:12.5px;color:#777}
.aipc-inv .aipc-inv-btn{display:flex;align-items:center;justify-content:center;width:100%;height:52px;margin-top:6px;padding:0 24px;font-size:16px;font-weight:700;color:#fff!important;text-decoration:none!important;background:#b4001d;border:0;border-radius:999px;cursor:pointer;box-shadow:0 6px 16px rgba(180,0,29,.25);transition:background .18s,transform .18s,box-shadow .18s}
.aipc-inv .aipc-inv-btn:hover{background:#8f0000;transform:translateY(-1px);box-shadow:0 10px 22px rgba(180,0,29,.3)}
.aipc-inv .aipc-inv-error{margin:0 0 18px;padding:12px 16px;font-size:14px;color:#8f0000;background:#fdf2f4;border:1px solid #e8b0b8;border-radius:16px}
.aipc-inv .aipc-inv-foot{margin:22px 0 0;text-align:center;font-size:14px;color:#777}
.aipc-inv .aipc-inv-foot a{font-weight:600;color:#b4001d;text-decoration:none}
.aipc-inv .aipc-inv-foot a:hover{text-decoration:underline}
@media (max-width:520px){.aipc-inv{margin:24px auto 48px}.aipc-inv-card{padding:30px 22px 26px}}
</style>';
}

function aipc_inv_wrap($inner)
{
    return aipc_inv_css() . '<div class="aipc-inv"><div class="aipc-inv-card">' . $inner . '</div></div>';
}

function aipc_inv_message($title, $help, $lang, $button = null, $href = null)
{
    $html = '<h1>' . esc_html(aipc_inv_t($title, $lang)) . '</h1><p class="aipc-inv-intro">' . esc_html(aipc_inv_t($help, $lang)) . '</p>';
    if ($button !== null && $href !== null) {
        $html .= '<a class="aipc-inv-btn" href="' . esc_url($href) . '">' . esc_html(aipc_inv_t($button, $lang)) . '</a>';
    }
    return aipc_inv_wrap($html);
}

function aipc_inv_form($token, $info, $lang, $error = '', $name = '')
{
    $company = isset($info['providerName']) ? (string) $info['providerName'] : '';
    $email   = isset($info['email']) ? (string) $info['email'] : '';

    $h  = '<h1>' . esc_html(aipc_inv_t('title', $lang)) . '</h1>';
    $h .= '<p class="aipc-inv-intro">' . esc_html(sprintf(aipc_inv_t('intro', $lang), $company !== '' ? $company : 'MIDRANGE')) . '</p>';
    if ($error !== '') {
        $h .= '<div class="aipc-inv-error" role="alert">' . esc_html($error) . '</div>';
    }

    $h .= '<form method="post" action="' . esc_url(home_url('/' . AIPC_INVITE_PATH . '/')) . '" autocomplete="on">';
    $h .= wp_nonce_field('aipc_invite', '_aipc_nonce', true, false);
    $h .= '<input type="hidden" name="token" value="' . esc_attr($token) . '">';

    $h .= '<div class="aipc-inv-field"><label for="aipc-inv-name">' . esc_html(aipc_inv_t('name', $lang)) . '</label>'
        . '<input id="aipc-inv-name" name="full_name" type="text" maxlength="100" required autocomplete="name" value="' . esc_attr($name) . '"></div>';
    $h .= '<div class="aipc-inv-field"><label for="aipc-inv-email">' . esc_html(aipc_inv_t('email', $lang)) . '</label>'
        . '<input id="aipc-inv-email" type="email" value="' . esc_attr($email) . '" readonly tabindex="-1"></div>';
    $h .= '<div class="aipc-inv-field"><label for="aipc-inv-pw">' . esc_html(aipc_inv_t('password', $lang)) . '</label>'
        . '<div class="aipc-inv-pw"><input id="aipc-inv-pw" name="password" type="password" minlength="10" required autocomplete="new-password">'
        . '<button type="button" class="aipc-inv-toggle" data-show="' . esc_attr(aipc_inv_t('show', $lang)) . '" data-hide="' . esc_attr(aipc_inv_t('hide', $lang)) . '">' . esc_html(aipc_inv_t('show', $lang)) . '</button></div>'
        . '<p class="aipc-inv-help">' . esc_html(aipc_inv_t('hint', $lang)) . '</p></div>';
    $h .= '<div class="aipc-inv-field"><label for="aipc-inv-pw2">' . esc_html(aipc_inv_t('password2', $lang)) . '</label>'
        . '<input id="aipc-inv-pw2" name="password2" type="password" minlength="10" required autocomplete="new-password"></div>';
    $h .= '<button class="aipc-inv-btn" type="submit">' . esc_html(aipc_inv_t('submit', $lang)) . '</button>';
    $h .= '</form>';
    $h .= '<p class="aipc-inv-foot">' . esc_html(aipc_inv_t('have', $lang)) . ' <a href="' . esc_url(home_url(AIPC_INVITE_LOGIN)) . '">' . esc_html(aipc_inv_t('login', $lang)) . '</a></p>';

    $h .= '<script>(function(){var b=document.querySelector(".aipc-inv-toggle"),i=document.getElementById("aipc-inv-pw"),j=document.getElementById("aipc-inv-pw2");'
        . 'if(!b||!i)return;b.addEventListener("click",function(){var s=i.type==="password";i.type=s?"text":"password";if(j)j.type=i.type;b.textContent=s?b.dataset.hide:b.dataset.show;});'
        . 'var f=i.form;f.addEventListener("submit",function(e){if(j&&i.value!==j.value){e.preventDefault();j.setCustomValidity(' . wp_json_encode(aipc_inv_t('err_match', $lang)) . ');j.reportValidity();}});'
        . 'if(j)j.addEventListener("input",function(){j.setCustomValidity("");});})();</script>';

    return aipc_inv_wrap($h);
}

function aipc_inv_existing_form($token, $info, $lang, $error = '')
{
    $company = isset($info['providerName']) ? (string) $info['providerName'] : '';
    $email   = isset($info['email']) ? (string) $info['email'] : '';

    $h  = '<h1>' . esc_html(aipc_inv_t('ex_title', $lang)) . '</h1>';
    $h .= '<p class="aipc-inv-intro">' . esc_html(sprintf(aipc_inv_t('ex_intro', $lang), $company !== '' ? $company : 'MIDRANGE')) . '</p>';
    if ($error !== '') {
        $h .= '<div class="aipc-inv-error" role="alert">' . esc_html($error) . '</div>';
    }

    $h .= '<form method="post" action="' . esc_url(home_url('/' . AIPC_INVITE_PATH . '/')) . '" autocomplete="on">';
    $h .= wp_nonce_field('aipc_invite', '_aipc_nonce', true, false);
    $h .= '<input type="hidden" name="token" value="' . esc_attr($token) . '">';
    $h .= '<input type="hidden" name="existing" value="1">';
    $h .= '<div class="aipc-inv-field"><label for="aipc-inv-email">' . esc_html(aipc_inv_t('email', $lang)) . '</label>'
        . '<input id="aipc-inv-email" type="email" value="' . esc_attr($email) . '" readonly tabindex="-1"></div>';
    $h .= '<div class="aipc-inv-field"><label for="aipc-inv-pw">' . esc_html(aipc_inv_t('password', $lang)) . '</label>'
        . '<div class="aipc-inv-pw"><input id="aipc-inv-pw" name="password" type="password" required autocomplete="current-password">'
        . '<button type="button" class="aipc-inv-toggle" data-show="' . esc_attr(aipc_inv_t('show', $lang)) . '" data-hide="' . esc_attr(aipc_inv_t('hide', $lang)) . '">' . esc_html(aipc_inv_t('show', $lang)) . '</button></div></div>';
    $h .= '<div class="aipc-inv-field"><label for="aipc-inv-npw">' . esc_html(aipc_inv_t('ex_newpw', $lang)) . '</label>'
        . '<input id="aipc-inv-npw" name="wp_password" type="password" required autocomplete="new-password">'
        . '<p class="aipc-inv-help">' . esc_html(aipc_inv_t('ex_newpw_hint', $lang)) . '</p></div>';
    $h .= '<button class="aipc-inv-btn" type="submit">' . esc_html(aipc_inv_t('ex_submit', $lang)) . '</button>';
    $h .= '</form>';
    if (!empty($info['signInUrl'])) {
        $h .= '<p class="aipc-inv-foot"><a href="' . esc_url($info['signInUrl']) . '">' . esc_html(aipc_inv_t('forgot', $lang)) . '</a></p>';
    }
    $h .= '<script>(function(){var b=document.querySelector(".aipc-inv-toggle"),i=document.getElementById("aipc-inv-pw");'
        . 'if(!b||!i)return;b.addEventListener("click",function(){var s=i.type==="password";i.type=s?"text":"password";b.textContent=s?b.dataset.hide:b.dataset.show;});})();</script>';

    return aipc_inv_wrap($h);
}

/* ------------------------------------------------------------------ serve */

function aipc_inv_password_ok($password)
{
    return strlen($password) >= 10 && preg_match('/[A-Za-z]/', $password) && preg_match('/[0-9]/', $password);
}

function aipc_inv_serve($token)
{
    // Private page: never cached, never indexed, and the link is not passed on to other sites.
    if (!defined('DONOTCACHEPAGE')) {
        define('DONOTCACHEPAGE', true);
    }
    nocache_headers();
    header('X-Robots-Tag: noindex, nofollow, noarchive');
    header('Referrer-Policy: no-referrer');
    add_filter('wp_robots', function ($robots) {
        $robots['noindex'] = true;
        $robots['nofollow'] = true;
        return $robots;
    });

    $status = 200;
    $html = '';
    $lang = 'de';

    if ($token === '') {
        $status = 404;
        $html = aipc_inv_message('invalid_title', 'invalid_help', $lang);
    } else {
        $result = aipc_inv_fetch_info($token);

        if ($result['status'] === 'invalid') {
            $status = 404;
            $html = aipc_inv_message('invalid_title', 'invalid_help', $lang);
        } elseif ($result['status'] !== 'ok') {
            $status = 503;
            $html = aipc_inv_message('unavail_title', 'unavail_help', $lang);
        } else {
            $info = $result['data'];
            $lang = isset($info['language']) && $info['language'] === 'en' ? 'en' : 'de';
            $email = isset($info['email']) ? sanitize_email($info['email']) : '';

            $kind = isset($info['accountKind']) ? (string) $info['accountKind'] : '';

            if (!empty($info['accountExists']) && $kind === 'publisher') {
                // A company login: the password is entered here and checked by the engine (never reset by a link).
                $error = '';
                if (isset($_SERVER['REQUEST_METHOD']) && $_SERVER['REQUEST_METHOD'] === 'POST') {
                    $pw = isset($_POST['password']) ? (string) wp_unslash($_POST['password']) : '';
                    $wp_pw = isset($_POST['wp_password']) ? (string) wp_unslash($_POST['wp_password']) : '';

                    if (!isset($_POST['_aipc_nonce']) || !wp_verify_nonce(sanitize_text_field(wp_unslash($_POST['_aipc_nonce'])), 'aipc_invite')) {
                        $error = aipc_inv_t('err_nonce', $lang);
                    } elseif ($pw === '') {
                        $error = aipc_inv_t('err_wrong_pw', $lang);
                    } elseif (!aipc_inv_password_ok($wp_pw)) {
                        $error = aipc_inv_t('err_weak', $lang);
                    } else {
                        list($code, $data) = aipc_inv_api('POST', '/api/ai/invitations/accept-midrange-existing', [
                            'token'    => $token,
                            'password' => $pw,
                        ]);

                        if ($code === 200 && is_array($data)) {
                            $provider_id = isset($data['providerId']) ? (string) $data['providerId'] : (isset($info['providerId']) ? (string) $info['providerId'] : '');
                            $name = isset($data['fullName']) && $data['fullName'] !== '' ? (string) $data['fullName'] : current(explode('@', $email));
                            $made = aipc_inv_create_account($provider_id, $email, $name, $wp_pw);

                            if ($made['state'] === 'logged_in' && $made['user'] instanceof WP_User) {
                                wp_clear_auth_cookie();
                                wp_set_current_user($made['user']->ID);
                                wp_set_auth_cookie($made['user']->ID, true);
                                do_action('wp_login', $made['user']->user_login, $made['user']);
                                wp_safe_redirect(home_url(AIPC_INVITE_DASHBOARD));
                                exit;
                            }

                            if ($made['state'] === 'existing_user') {
                                $html = aipc_inv_message('wp_exists_title', 'wp_exists_help', $lang, 'login', home_url(AIPC_INVITE_LOGIN));
                            } elseif ($made['state'] === 'no_profile') {
                                $review = isset($data['loginUrl']) ? (string) $data['loginUrl'] : '';
                                $html = aipc_inv_message('no_profile_title', 'no_profile_help', $lang, 'go_review', $review);
                            } else {
                                $html = aipc_inv_message('unavail_title', 'err_generic', $lang);
                                $status = 500;
                            }
                        } elseif ($code === 401) {
                            $error = aipc_inv_t('err_wrong_pw', $lang);
                        } elseif ($code === 429) {
                            $error = aipc_inv_t('err_limit', $lang);
                        } elseif ($code === 400) {
                            $status = 404;
                            $html = aipc_inv_message('invalid_title', 'invalid_help', $lang);
                        } elseif ($code === 409) {
                            $html = aipc_inv_message('exists_title', 'exists_help', $lang, 'exists_btn', isset($info['signInUrl']) ? $info['signInUrl'] : '');
                        } else {
                            $error = aipc_inv_t('err_generic', $lang);
                        }
                    }
                }

                if ($html === '') {
                    $html = aipc_inv_existing_form($token, $info, $lang, $error);
                }
            } elseif (!empty($info['accountExists'])) {
                // Other kinds of account (regular user, admin) sign in on the platform instead.
                $html = aipc_inv_message('exists_title', 'exists_help', $lang, 'exists_btn', isset($info['signInUrl']) ? $info['signInUrl'] : '');
            } elseif (isset($_SERVER['REQUEST_METHOD']) && $_SERVER['REQUEST_METHOD'] === 'POST') {
                $name = isset($_POST['full_name']) ? trim(sanitize_text_field(wp_unslash($_POST['full_name']))) : '';
                $pw   = isset($_POST['password']) ? (string) wp_unslash($_POST['password']) : '';
                $pw2  = isset($_POST['password2']) ? (string) wp_unslash($_POST['password2']) : '';
                $error = '';

                if (!isset($_POST['_aipc_nonce']) || !wp_verify_nonce(sanitize_text_field(wp_unslash($_POST['_aipc_nonce'])), 'aipc_invite')) {
                    $error = aipc_inv_t('err_nonce', $lang);
                } elseif ($name === '') {
                    $error = aipc_inv_t('err_name', $lang);
                } elseif ($pw !== $pw2) {
                    $error = aipc_inv_t('err_match', $lang);
                } elseif (!aipc_inv_password_ok($pw)) {
                    $error = aipc_inv_t('err_weak', $lang);
                }

                if ($error === '') {
                    list($code, $data) = aipc_inv_api('POST', '/api/ai/invitations/accept-midrange', [
                        'token'    => $token,
                        'fullName' => $name,
                        'password' => $pw,
                    ]);

                    if ($code === 200 && is_array($data)) {
                        $provider_id = isset($data['providerId']) ? (string) $data['providerId'] : (isset($info['providerId']) ? (string) $info['providerId'] : '');
                        $made = aipc_inv_create_account($provider_id, $email, $name, $pw);

                        if ($made['state'] === 'logged_in' && $made['user'] instanceof WP_User) {
                            wp_clear_auth_cookie();
                            wp_set_current_user($made['user']->ID);
                            wp_set_auth_cookie($made['user']->ID, true);
                            do_action('wp_login', $made['user']->user_login, $made['user']);
                            wp_safe_redirect(home_url(AIPC_INVITE_DASHBOARD));
                            exit;
                        }

                        if ($made['state'] === 'existing_user') {
                            $html = aipc_inv_message('wp_exists_title', 'wp_exists_help', $lang, 'login', home_url(AIPC_INVITE_LOGIN));
                        } elseif ($made['state'] === 'no_profile') {
                            $review = isset($data['loginUrl']) ? (string) $data['loginUrl'] : '';
                            $html = aipc_inv_message('no_profile_title', 'no_profile_help', $lang, 'go_review', $review);
                        } else {
                            $html = aipc_inv_message('unavail_title', 'err_generic', $lang);
                            $status = 500;
                        }
                    } elseif ($code === 400 && is_array($data) && isset($data['code']) && $data['code'] === 'weak_password') {
                        $error = aipc_inv_t('err_weak', $lang);
                    } elseif ($code === 400) {
                        $status = 404;
                        $html = aipc_inv_message('invalid_title', 'invalid_help', $lang);
                    } elseif ($code === 409 && is_array($data) && isset($data['code']) && $data['code'] === 'account_exists') {
                        $html = aipc_inv_message('exists_title', 'exists_help', $lang, 'exists_btn', isset($info['signInUrl']) ? $info['signInUrl'] : '');
                    } elseif ($code === 429) {
                        $error = aipc_inv_t('err_limit', $lang);
                    } else {
                        $error = aipc_inv_t('err_generic', $lang);
                    }
                }

                if ($html === '') {
                    $html = aipc_inv_form($token, $info, $lang, $error, $name);
                }
            } else {
                $html = aipc_inv_form($token, $info, $lang);
            }
        }
    }

    status_header($status);
    add_filter('pre_get_document_title', function () use ($lang) {
        return aipc_inv_t('title', $lang);
    });

    global $wp_query;
    if (isset($wp_query)) {
        $wp_query->is_404 = false;
    }

    // Inside the site's own header and footer, so it looks like part of MIDRANGE.
    get_header();
    echo $html; // phpcs:ignore WordPress.Security.EscapeOutput -- every value is escaped inside aipc_inv_*().
    get_footer();
    exit;
}

add_action('template_redirect', function () {
    $token = aipc_inv_token_from_request();
    if ($token !== null) {
        aipc_inv_serve($token);
    }
}, 1);
