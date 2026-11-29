<?php
/**
 * MIDRANGE preview page.
 *
 * A company contact invited to MIDRANGE is sent to /ai-vorschau/<link>/ on this site and sees their provider page
 * and pieces as they will look once published, BEFORE anything is public. The page is built live from the AI
 * Publishing server on every visit, so unapproved drafts are never copied into this WordPress.
 *
 * - The personal link is checked by the AI Publishing server (signed, expiring, cancelled when access is removed).
 * - This site only asks for it, using the connector's own API key (the same one the AI Publishing server uses).
 * - The page is never indexed, never cached, and does not pass the link on to other sites.
 */

if (!defined('ABSPATH')) {
    exit;
}

const AIPC_PREVIEW_PATH = 'ai-vorschau';
const AIPC_OPTION_PREVIEW_API = 'aipc_preview_api_url';

/* ───────────────────────── settings ───────────────────────── */

/**
 * Cleans the address of the AI Publishing server: scheme + host (+ port) only. https is required, except for
 * localhost during development. Returns null when it is not usable.
 */
function aipc_preview_clean_api_url($raw)
{
    $url = esc_url_raw(trim((string) $raw));
    if ($url === '') {
        return null;
    }

    $parts = wp_parse_url($url);
    if (empty($parts['scheme']) || empty($parts['host']) || isset($parts['user']) || isset($parts['pass'])) {
        return null;
    }

    $host = strtolower($parts['host']);
    $is_local = in_array($host, ['localhost', '127.0.0.1'], true);

    if ($parts['scheme'] !== 'https' && !($parts['scheme'] === 'http' && $is_local)) {
        return null;
    }

    return $parts['scheme'] . '://' . $host . (isset($parts['port']) ? ':' . (int) $parts['port'] : '');
}

/* ───────────────────────── text ───────────────────────── */

function aipc_pv_t($key, $lang)
{
    static $labels = [
        'banner' => ['de' => 'Vorschau – nicht öffentlich. Diese Seite sehen nur Sie, über Ihren persönlichen Link.', 'en' => 'Preview – not public. Only you can see this page, through your personal link.'],
        'valid_until' => ['de' => 'Link gültig bis', 'en' => 'Link valid until'],
        'about' => ['de' => 'Über uns', 'en' => 'About'],
        'specialties' => ['de' => 'Schwerpunkte', 'en' => 'Specialties'],
        'article' => ['de' => 'Beiträge', 'en' => 'Posts'],
        'whitepaper' => ['de' => 'Whitepaper', 'en' => 'Whitepapers'],
        'webinar' => ['de' => 'Webinare', 'en' => 'Webinars'],
        'live' => ['de' => 'Freigegeben', 'en' => 'Approved'],
        'unapproved' => ['de' => 'Nicht freigegeben', 'en' => 'Not approved'],
        'pending_changes' => ['de' => 'Änderungen warten auf Freigabe', 'en' => 'Changes waiting for approval'],
        'not_approved_count' => ['de' => 'davon nicht freigegeben', 'en' => 'not approved'],
        'read' => ['de' => 'Lesen', 'en' => 'Read'],
        'back' => ['de' => '← Zurück zur Übersicht', 'en' => '← Back to the overview'],
        'words' => ['de' => 'Wörter', 'en' => 'words'],
        'empty' => ['de' => 'Noch keine Inhalte.', 'en' => 'No content yet.'],
        'edit' => ['de' => 'Bearbeiten und Freigabe anfragen', 'en' => 'Edit and request approval'],
        'book' => ['de' => 'Buchen', 'en' => 'Book'],
        'actions_help' => ['de' => 'Bearbeiten, Freigabe und Buchung erfolgen in Ihrem Prüfbereich.', 'en' => 'Editing, approval and booking happen in your review area.'],
        'not_live_note' => ['de' => 'Dies ist noch nicht die veröffentlichte Version.', 'en' => 'This is not the published version yet.'],
        'invalid_title' => ['de' => 'Dieser Vorschau-Link ist nicht (mehr) gültig.', 'en' => 'This preview link is not valid (any more).'],
        'invalid_help' => ['de' => 'Bitte öffnen Sie die Vorschau erneut aus Ihrem Prüfbereich oder bitten Sie um einen neuen Link.', 'en' => 'Please open the preview again from your review area or ask for a new link.'],
        'unavailable_title' => ['de' => 'Die Vorschau ist gerade nicht erreichbar.', 'en' => 'The preview is not available right now.'],
        'unavailable_help' => ['de' => 'Bitte versuchen Sie es in ein paar Minuten erneut.', 'en' => 'Please try again in a few minutes.'],
        'preview' => ['de' => 'Vorschau', 'en' => 'Preview'],
    ];

    return $labels[$key][$lang] ?? ($labels[$key]['de'] ?? $key);
}

/* ───────────────────────── page ───────────────────────── */

function aipc_pv_paragraphs($text)
{
    $out = '';
    foreach (preg_split('/\r?\n+/', trim((string) $text)) as $line) {
        if (trim($line) !== '') {
            $out .= '<p>' . esc_html(trim($line)) . '</p>';
        }
    }

    return $out;
}

function aipc_pv_css()
{
    return <<<'CSS'
.aipc-pv{--red:#AE052A;--blue:#457B9D;--text:#1D1D1D;--muted:#6b7280;--line:#e5e7eb;--soft:#f6f7f9;font-family:Inter,Roboto,system-ui,-apple-system,"Segoe UI",sans-serif;color:var(--text);max-width:1100px;margin:0 auto;padding:24px 16px 64px;line-height:1.6}
.aipc-pv *{box-sizing:border-box}
.aipc-pv a{color:var(--blue)}
.aipc-pv-banner{background:#fef3c7;color:#92400e;border:1px solid #fde68a;border-radius:12px;padding:12px 16px;font-size:14px;font-weight:600;margin-bottom:18px}
.aipc-pv-banner small{display:block;font-weight:400;margin-top:2px}
.aipc-pv-hero{border:1px solid var(--line);border-radius:20px;overflow:hidden;background:#fff;margin-bottom:22px}
.aipc-pv-cover{height:200px;background:var(--soft) center/cover no-repeat}
.aipc-pv-hero-body{padding:22px 26px 26px;display:flex;gap:20px;align-items:flex-start;flex-wrap:wrap}
.aipc-pv-logo{width:96px;height:96px;border-radius:16px;border:1px solid var(--line);background:#fff;object-fit:contain;padding:8px;flex:none}
.aipc-pv-cover+.aipc-pv-hero-body .aipc-pv-logo{margin-top:-58px}
.aipc-pv-hero-text{flex:1;min-width:240px}
.aipc-pv h1{font-size:30px;line-height:1.2;margin:0 0 6px;font-weight:800;letter-spacing:-.01em}
.aipc-pv-headline{font-size:17px;color:var(--blue);font-weight:600;margin:0 0 8px}
.aipc-pv-short{margin:0 0 12px;color:#374151}
.aipc-pv-meta{display:flex;flex-wrap:wrap;gap:8px}
.aipc-pv-chip{display:inline-block;background:var(--soft);border:1px solid var(--line);border-radius:999px;padding:4px 12px;font-size:13px;color:#374151}
.aipc-pv-card{border:1px solid var(--line);border-radius:18px;background:#fff;padding:24px 26px;margin-bottom:22px}
.aipc-pv h2{font-size:20px;margin:0 0 10px;font-weight:800}
.aipc-pv-specs{margin:12px 0 0;padding:0;list-style:none;display:flex;flex-wrap:wrap;gap:8px}
.aipc-pv-specs li{background:#fff;border:1px solid var(--blue);color:var(--blue);border-radius:999px;padding:3px 12px;font-size:13px;font-weight:600}
.aipc-pv-tabs{display:flex;gap:8px;flex-wrap:wrap;margin:0 0 16px}
.aipc-pv-tab{appearance:none;border:1px solid var(--line);background:#fff;border-radius:999px;padding:8px 16px;font:inherit;font-size:14px;font-weight:700;cursor:pointer;color:var(--text)}
.aipc-pv-tab[aria-selected="true"]{background:var(--text);border-color:var(--text);color:#fff}
.aipc-pv-count{display:inline-block;min-width:22px;text-align:center;border-radius:999px;background:rgba(127,127,127,.18);padding:0 7px;margin-left:6px;font-size:12px}
.aipc-pv-count.warn{background:#fcd34d;color:#78350f}
.aipc-pv-grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(300px,1fr));gap:16px}
.aipc-pv-piece{border:1px solid var(--line);border-radius:16px;overflow:hidden;background:#fff;display:flex;flex-direction:column}
.aipc-pv-piece-img{height:150px;background:var(--soft) center/cover no-repeat}
.aipc-pv-piece-body{padding:16px 18px 18px;display:flex;flex-direction:column;gap:8px;flex:1}
.aipc-pv-piece h3{font-size:17px;line-height:1.3;margin:0;font-weight:800}
.aipc-pv-piece p{margin:0;color:#4b5563;font-size:14px}
.aipc-pv-pill{align-self:flex-start;border-radius:999px;padding:2px 10px;font-size:12px;font-weight:700;background:#dcfce7;color:#166534}
.aipc-pv-pill.warn{background:#fef3c7;color:#92400e}
.aipc-pv-foot{margin-top:auto;display:flex;align-items:center;justify-content:space-between;gap:8px;font-size:12px;color:var(--muted)}
.aipc-pv-btn{display:inline-block;background:var(--red);color:#fff!important;text-decoration:none;border-radius:999px;padding:9px 18px;font-size:14px;font-weight:700}
.aipc-pv-btn.ghost{background:#fff;color:var(--text)!important;border:1px solid var(--line)}
.aipc-pv-actions{display:flex;gap:10px;flex-wrap:wrap;margin:18px 0 6px}
.aipc-pv-help{font-size:12.5px;color:var(--muted);margin:0}
.aipc-pv-article h1{font-size:28px}
.aipc-pv-article .aipc-pv-body{font-size:17px;margin-top:14px}
.aipc-pv-article .aipc-pv-body h2,.aipc-pv-article .aipc-pv-body h3{margin:26px 0 8px}
.aipc-pv-article .aipc-pv-body img{max-width:100%;height:auto}
.aipc-pv-note{background:#fff7ed;border:1px solid #fed7aa;color:#9a3412;border-radius:12px;padding:10px 14px;font-size:14px;margin:14px 0}
.aipc-pv-back{display:inline-block;margin-bottom:14px;font-weight:600;text-decoration:none}
.aipc-pv-empty{color:var(--muted);padding:12px 2px}
.aipc-pv-center{text-align:center;padding:64px 16px}
@media (max-width:640px){.aipc-pv h1{font-size:24px}.aipc-pv-cover{height:130px}.aipc-pv-logo{width:76px;height:76px}.aipc-pv-cover+.aipc-pv-hero-body .aipc-pv-logo{margin-top:-46px}.aipc-pv-hero-body,.aipc-pv-card{padding:18px}}
CSS;
}

function aipc_pv_marker_pill($marker, $lang)
{
    if ($marker === 'unapproved' || $marker === 'pending_changes') {
        return '<span class="aipc-pv-pill warn">' . esc_html(aipc_pv_t($marker, $lang)) . '</span>';
    }

    return '<span class="aipc-pv-pill">' . esc_html(aipc_pv_t('live', $lang)) . '</span>';
}

/** One piece on its own (the "full view"). */
function aipc_pv_render_piece(array $piece, array $data, $lang, $overview_url)
{
    $review = isset($piece['reviewUrl']) ? esc_url($piece['reviewUrl']) : '';
    $marker = isset($piece['marker']) ? $piece['marker'] : 'live';

    $html = '<div class="aipc-pv-card aipc-pv-article">';
    $html .= '<a class="aipc-pv-back" href="' . esc_url($overview_url) . '">' . esc_html(aipc_pv_t('back', $lang)) . '</a><br>';
    $html .= aipc_pv_marker_pill($marker, $lang);
    $html .= '<h1>' . esc_html($piece['title'] ?? '') . '</h1>';

    if (!empty($piece['subtitle'])) {
        $html .= '<p class="aipc-pv-headline">' . esc_html($piece['subtitle']) . '</p>';
    }

    if ($marker !== 'live') {
        $html .= '<div class="aipc-pv-note">' . esc_html(aipc_pv_t('not_live_note', $lang)) . '</div>';
    }

    if (!empty($piece['coverUrl'])) {
        $html .= '<img src="' . esc_url($piece['coverUrl']) . '" alt="" style="max-width:100%;border-radius:14px;margin-top:10px" loading="lazy">';
    }

    $html .= '<div class="aipc-pv-body">' . wp_kses_post($piece['bodyHtml'] ?? '') . '</div>';

    if ($review !== '') {
        $html .= '<div class="aipc-pv-actions"><a class="aipc-pv-btn" href="' . $review . '">' . esc_html(aipc_pv_t('edit', $lang)) . '</a>';
        if (!empty($piece['canBook'])) {
            $html .= '<a class="aipc-pv-btn ghost" href="' . $review . '">' . esc_html(aipc_pv_t('book', $lang)) . '</a>';
        }
        $html .= '</div><p class="aipc-pv-help">' . esc_html(aipc_pv_t('actions_help', $lang)) . '</p>';
    }

    return $html . '</div>';
}

/**
 * The whole preview page as HTML (no WordPress needed apart from the escaping helpers, so it can be checked on
 * its own). $overview_url is the address of the page itself; $piece_id selects the full view of one piece.
 */
function aipc_pv_render(array $data, $piece_id, $overview_url)
{
    $lang = (isset($data['language']) && $data['language'] === 'en') ? 'en' : 'de';
    $company = isset($data['company']) && is_array($data['company']) ? $data['company'] : [];
    $pieces = isset($data['pieces']) && is_array($data['pieces']) ? $data['pieces'] : [];
    $counts = isset($data['counts']) && is_array($data['counts']) ? $data['counts'] : [];

    $out = '<style>' . aipc_pv_css() . '</style><div class="aipc-pv" lang="' . esc_attr($lang) . '">';

    // The "not public" banner is always there, on every view.
    $until = '';
    if (!empty($data['expiresAt'])) {
        $time = strtotime((string) $data['expiresAt']);
        if ($time) {
            $until = '<small>' . esc_html(aipc_pv_t('valid_until', $lang)) . ' ' . esc_html(gmdate('d.m.Y', $time)) . '</small>';
        }
    }
    $out .= '<div class="aipc-pv-banner" role="note">' . esc_html(aipc_pv_t('banner', $lang)) . $until . '</div>';

    // Full view of one piece.
    if ($piece_id !== null && $piece_id !== '') {
        foreach ($pieces as $piece) {
            if (isset($piece['id']) && (string) $piece['id'] === (string) $piece_id) {
                return $out . aipc_pv_render_piece($piece, $data, $lang, $overview_url) . '</div>';
            }
        }
    }

    // Hero.
    $out .= '<div class="aipc-pv-hero">';
    if (!empty($company['headerImageUrl'])) {
        $out .= '<div class="aipc-pv-cover" style="background-image:url(\'' . esc_url($company['headerImageUrl']) . '\')"></div>';
    }
    $out .= '<div class="aipc-pv-hero-body">';
    if (!empty($company['logoUrl'])) {
        $out .= '<img class="aipc-pv-logo" src="' . esc_url($company['logoUrl']) . '" alt="" loading="lazy">';
    }
    $out .= '<div class="aipc-pv-hero-text"><h1>' . esc_html($company['name'] ?? '') . '</h1>';
    if (!empty($company['headline'])) {
        $out .= '<p class="aipc-pv-headline">' . esc_html($company['headline']) . '</p>';
    }
    if (!empty($company['shortDescription'])) {
        $out .= '<p class="aipc-pv-short">' . esc_html($company['shortDescription']) . '</p>';
    }

    $chips = '';
    foreach ((array) ($company['categories'] ?? []) as $category) {
        $chips .= '<span class="aipc-pv-chip">' . esc_html($category) . '</span>';
    }
    if (!empty($company['headquarters'])) {
        $chips .= '<span class="aipc-pv-chip">' . esc_html($company['headquarters']) . '</span>';
    }
    if (!empty($company['website'])) {
        $chips .= '<a class="aipc-pv-chip" href="' . esc_url($company['website']) . '" target="_blank" rel="nofollow noopener noreferrer">' . esc_html(preg_replace('#^https?://(www\.)?#', '', rtrim((string) $company['website'], '/'))) . '</a>';
    }
    if (!empty($company['email'])) {
        $chips .= '<a class="aipc-pv-chip" href="mailto:' . esc_attr($company['email']) . '">' . esc_html($company['email']) . '</a>';
    }
    if (!empty($company['phone'])) {
        $chips .= '<span class="aipc-pv-chip">' . esc_html($company['phone']) . '</span>';
    }
    if ($chips !== '') {
        $out .= '<div class="aipc-pv-meta">' . $chips . '</div>';
    }
    $out .= '</div></div></div>';

    // About.
    if (!empty($company['overview']) || !empty($company['specialties'])) {
        $out .= '<div class="aipc-pv-card"><h2>' . esc_html(aipc_pv_t('about', $lang)) . '</h2>' . aipc_pv_paragraphs($company['overview'] ?? '');
        if (!empty($company['specialties'])) {
            $out .= '<ul class="aipc-pv-specs">';
            foreach ((array) $company['specialties'] as $specialty) {
                $out .= '<li>' . esc_html($specialty) . '</li>';
            }
            $out .= '</ul>';
        }
        $out .= '</div>';
    }

    // Tabs: one per type, with a grey total and a yellow "not approved" count.
    $types = ['article', 'whitepaper', 'webinar'];
    $first = $types[0];
    foreach ($types as $type) {
        if (!empty($counts[$type]['total'])) {
            $first = $type;
            break;
        }
    }

    $out .= '<div class="aipc-pv-card"><div class="aipc-pv-tabs" role="tablist">';
    foreach ($types as $type) {
        $total = (int) ($counts[$type]['total'] ?? 0);
        $open = (int) ($counts[$type]['notApproved'] ?? 0);
        $out .= '<button type="button" class="aipc-pv-tab" role="tab" data-aipc-tab="' . esc_attr($type) . '" aria-selected="' . ($type === $first ? 'true' : 'false') . '">'
            . esc_html(aipc_pv_t($type, $lang))
            . '<span class="aipc-pv-count">' . $total . '</span>'
            . ($open > 0 ? '<span class="aipc-pv-count warn" title="' . esc_attr(aipc_pv_t('not_approved_count', $lang)) . '">' . $open . '</span>' : '')
            . '</button>';
    }
    $out .= '</div>';

    foreach ($types as $type) {
        $out .= '<div data-aipc-panel="' . esc_attr($type) . '"' . ($type === $first ? '' : ' hidden') . '>';
        $any = false;
        $out .= '<div class="aipc-pv-grid">';

        foreach ($pieces as $piece) {
            if (($piece['type'] ?? '') !== $type) {
                continue;
            }
            $any = true;
            $link = esc_url(add_query_arg('piece', rawurlencode((string) ($piece['id'] ?? '')), $overview_url));

            $out .= '<article class="aipc-pv-piece">';
            if (!empty($piece['coverUrl'])) {
                $out .= '<div class="aipc-pv-piece-img" style="background-image:url(\'' . esc_url($piece['coverUrl']) . '\')"></div>';
            }
            $out .= '<div class="aipc-pv-piece-body">' . aipc_pv_marker_pill($piece['marker'] ?? 'live', $lang);
            $out .= '<h3>' . esc_html($piece['title'] ?? '') . '</h3>';
            if (!empty($piece['excerpt'])) {
                $out .= '<p>' . esc_html($piece['excerpt']) . '</p>';
            }
            $out .= '<div class="aipc-pv-foot"><span>' . (int) ($piece['wordCount'] ?? 0) . ' ' . esc_html(aipc_pv_t('words', $lang)) . '</span>'
                . '<a class="aipc-pv-btn" href="' . $link . '">' . esc_html(aipc_pv_t('read', $lang)) . '</a></div>';
            $out .= '</div></article>';
        }

        $out .= '</div>';
        if (!$any) {
            $out .= '<p class="aipc-pv-empty">' . esc_html(aipc_pv_t('empty', $lang)) . '</p>';
        }
        $out .= '</div>';
    }
    $out .= '</div>';

    $out .= '<script>(function(){var r=document.querySelector(".aipc-pv");if(!r){return}var b=r.querySelectorAll("[data-aipc-tab]");var p=r.querySelectorAll("[data-aipc-panel]");'
        . 'function s(n){b.forEach(function(x){x.setAttribute("aria-selected",x.getAttribute("data-aipc-tab")===n?"true":"false")});p.forEach(function(x){x.hidden=x.getAttribute("data-aipc-panel")!==n})}'
        . 'b.forEach(function(x){x.addEventListener("click",function(){s(x.getAttribute("data-aipc-tab"))})})})();</script>';

    return $out . '</div>';
}

/** A short message page (invalid link, server not reachable). */
function aipc_pv_render_message($title_key, $help_key, $lang)
{
    return '<style>' . aipc_pv_css() . '</style><div class="aipc-pv"><div class="aipc-pv-card aipc-pv-center"><h2>'
        . esc_html(aipc_pv_t($title_key, $lang)) . '</h2><p class="aipc-pv-help">' . esc_html(aipc_pv_t($help_key, $lang)) . '</p></div></div>';
}

/* ───────────────────────── serving ───────────────────────── */

/** The link in the address, if this request is for the preview page; otherwise null. */
function aipc_preview_token_from_request()
{
    $uri = isset($_SERVER['REQUEST_URI']) ? (string) $_SERVER['REQUEST_URI'] : '';
    $path = (string) wp_parse_url($uri, PHP_URL_PATH);

    // The site may live in a sub-folder.
    $base = rtrim((string) wp_parse_url(home_url('/'), PHP_URL_PATH), '/');
    if ($base !== '' && strpos($path, $base) === 0) {
        $path = substr($path, strlen($base));
    }

    if (!preg_match('#^/' . AIPC_PREVIEW_PATH . '/([A-Za-z0-9._-]{20,600})/?$#', $path, $m)) {
        return null;
    }

    return $m[1];
}

/** Asks the AI Publishing server for what this link may see. */
function aipc_preview_fetch($token)
{
    $api = aipc_preview_clean_api_url(get_option(AIPC_OPTION_PREVIEW_API, defined('AIPC_DEFAULT_API') ? AIPC_DEFAULT_API : ''));
    $key = (string) get_option(AIPC_OPTION_KEY);
    if ($api === null || $key === '') {
        return ['status' => 'unavailable'];
    }

    $response = wp_remote_get($api . '/api/midrange-preview/' . rawurlencode($token), [
        'timeout' => 20,
        'redirection' => 0,
        'headers' => ['X-API-Key' => $key, 'Accept' => 'application/json'],
    ]);

    if (is_wp_error($response)) {
        return ['status' => 'unavailable'];
    }

    $code = (int) wp_remote_retrieve_response_code($response);
    if ($code === 404) {
        return ['status' => 'invalid'];
    }
    if ($code !== 200) {
        return ['status' => 'unavailable'];
    }

    $data = json_decode((string) wp_remote_retrieve_body($response), true);
    if (!is_array($data) || empty($data['valid'])) {
        return ['status' => 'invalid'];
    }

    return ['status' => 'ok', 'data' => $data];
}

function aipc_preview_serve($token)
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

    $result = aipc_preview_fetch($token);
    $lang = isset($result['data']['language']) && $result['data']['language'] === 'en' ? 'en' : 'de';

    if ($result['status'] === 'ok') {
        status_header(200);
        $company = isset($result['data']['company']['name']) ? (string) $result['data']['company']['name'] : '';
        $title = aipc_pv_t('preview', $lang) . ($company !== '' ? ' – ' . $company : '');
        add_filter('pre_get_document_title', function () use ($title) {
            return $title;
        });

        $overview_url = home_url('/' . AIPC_PREVIEW_PATH . '/' . rawurlencode($token) . '/');
        $piece = isset($_GET['piece']) ? sanitize_text_field(wp_unslash($_GET['piece'])) : null;
        $html = aipc_pv_render($result['data'], $piece, $overview_url);
    } elseif ($result['status'] === 'invalid') {
        status_header(404);
        $html = aipc_pv_render_message('invalid_title', 'invalid_help', 'de');
    } else {
        status_header(503);
        $html = aipc_pv_render_message('unavailable_title', 'unavailable_help', 'de');
    }

    global $wp_query;
    if (isset($wp_query)) {
        $wp_query->is_404 = false;
    }

    // Inside the site's own header and footer, so it looks like part of MIDRANGE.
    get_header();
    echo $html; // phpcs:ignore WordPress.Security.EscapeOutput -- every value is escaped inside aipc_pv_render*().
    get_footer();
    exit;
}

add_action('template_redirect', function () {
    $token = aipc_preview_token_from_request();
    if ($token !== null) {
        aipc_preview_serve($token);
    }
}, 1);
