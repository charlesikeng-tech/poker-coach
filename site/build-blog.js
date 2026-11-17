#!/usr/bin/env node
// @ts-check
"use strict";

/**
 * build-blog.js — Converts Markdown posts (blog/_posts/*.md) into static HTML
 * pages using the template (blog/_template.html) and generates a blog index page.
 *
 * Usage: node build-blog.js
 *
 * Each .md file must start with YAML frontmatter:
 *   ---
 *   title: "Article title"
 *   description: "Meta description for SEO"
 *   date: 2026-11-06
 *   slug: article-slug
 *   image: assets/og.png          # optional, defaults to assets/og.png
 *   ---
 */

const fs = require("fs");
const path = require("path");
const matter = require("gray-matter");
const { marked } = require("marked");

const SITE_DIR = __dirname;
const POSTS_DIR = path.join(SITE_DIR, "blog", "_posts");
const TEMPLATE_PATH = path.join(SITE_DIR, "blog", "_template.html");
const OUTPUT_DIR = path.join(SITE_DIR, "blog");
const INDEX_PATH = path.join(OUTPUT_DIR, "index.html");

// ── Read template ──
const template = fs.readFileSync(TEMPLATE_PATH, "utf-8");

// ── Discover and parse posts ──
const mdFiles = fs
  .readdirSync(POSTS_DIR)
  .filter((f) => f.endsWith(".md"))
  .sort()
  .reverse(); // newest first by filename convention (YYYY-MM-DD-slug.md)

/** @type {{ title: string, description: string, date: Date, slug: string, image: string, content: string, translations: string[] }[]} */
const posts = [];

for (const file of mdFiles) {
  const raw = fs.readFileSync(path.join(POSTS_DIR, file), "utf-8");
  const { data, content } = matter(raw);

  if (!data.title || !data.description || !data.date || !data.slug) {
    console.warn(
      `⚠ Skipping ${file}: missing required frontmatter (title, description, date, slug)`,
    );
    continue;
  }

  const htmlContent = marked.parse(content, { async: false });

  posts.push({
    title: data.title,
    description: data.description,
    date: new Date(data.date),
    slug: data.slug,
    image: data.image || "assets/og.png",
    content: /** @type {string} */ (htmlContent),
    translations: Array.isArray(data.translations) ? data.translations : [],
  });
}

console.log(`📝 ${posts.length} article(s) found`);

// ── Language prefixes for hreflang ──
const LANG_PREFIXES = { en: "/en", es: "/es" };

// ── Generate article pages ──
for (const post of posts) {
  const isoDate = post.date.toISOString().split("T")[0];
  const displayDate = post.date.toLocaleDateString("fr-FR", {
    year: "numeric",
    month: "long",
    day: "numeric",
  });

  const hreflangTags = buildHreflangTags(post.slug, post.translations);

  const html = template
    .replaceAll("{{title}}", escHtml(post.title))
    .replaceAll("{{description}}", escAttr(post.description))
    .replaceAll("{{slug}}", post.slug)
    .replaceAll("{{image}}", post.image)
    .replaceAll("{{isoDate}}", isoDate)
    .replaceAll("{{displayDate}}", displayDate)
    .replaceAll("{{content}}", post.content)
    .replaceAll("{{hreflang}}", hreflangTags);

  const outPath = path.join(OUTPUT_DIR, `${post.slug}.html`);
  fs.writeFileSync(outPath, html, "utf-8");
  console.log(`  ✓ blog/${post.slug}.html`);
}

// ── Generate blog index ──
const indexHtml = buildIndex(posts);
fs.writeFileSync(INDEX_PATH, indexHtml, "utf-8");
console.log(`  ✓ blog/index.html (${posts.length} articles)`);

// ── Generate RSS feed ──
const rssFeed = buildRss(posts);
const RSS_PATH = path.join(OUTPUT_DIR, "feed.xml");
fs.writeFileSync(RSS_PATH, rssFeed, "utf-8");
console.log(`  ✓ blog/feed.xml (${posts.length} items)`);

console.log("✅ Blog built successfully");

// ────────────────────────────────────────────
// Helpers
// ────────────────────────────────────────────

/**
 * Build RSS 2.0 feed.
 * @param {{ title: string, description: string, date: Date, slug: string }[]} posts
 * @returns {string}
 */
function buildRss(posts) {
  const items = posts
    .map((post) => {
      const isoDate = post.date.toUTCString();
      return `    <item>
      <title>${escXml(post.title)}</title>
      <link>https://nutsiq.com/blog/${post.slug}</link>
      <guid isPermaLink="true">https://nutsiq.com/blog/${post.slug}</guid>
      <description>${escXml(post.description)}</description>
      <pubDate>${isoDate}</pubDate>
    </item>`;
    })
    .join("\n");

  return `<?xml version="1.0" encoding="UTF-8"?>
<rss version="2.0" xmlns:atom="http://www.w3.org/2005/Atom">
  <channel>
    <title>Blog NutsIQ — Stratégie poker et analyse de leaks</title>
    <link>https://nutsiq.com/blog/</link>
    <description>Articles de stratégie poker : analyse de leaks, push/fold, cotes du pot, profiling adversaires.</description>
    <language>fr</language>
    <atom:link href="https://nutsiq.com/blog/feed.xml" rel="self" type="application/rss+xml" />
    <image>
      <url>https://nutsiq.com/assets/og.png</url>
      <title>Blog NutsIQ</title>
      <link>https://nutsiq.com/blog/</link>
    </image>
${items}
  </channel>
</rss>`;
}

/** @param {string} s */
function escXml(s) {
  return s
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&apos;");
}

/**
 * Build hreflang link tags for a blog article.
 * @param {string} slug
 * @param {string[]} translations - language codes (e.g. ["en", "es"])
 * @returns {string}
 */
function buildHreflangTags(slug, translations) {
  if (translations.length === 0) return "";
  const base = `https://nutsiq.com/blog/${slug}`;
  let tags = `\n    <link rel="alternate" hreflang="fr" href="${base}" />`;
  for (const lang of translations) {
    const prefix = LANG_PREFIXES[lang] || `/${lang}`;
    tags += `\n    <link rel="alternate" hreflang="${lang}" href="https://nutsiq.com${prefix}/blog/${slug}" />`;
  }
  tags += `\n    <link rel="alternate" hreflang="x-default" href="${base}" />`;
  return tags;
}

/** @param {string} s */
function escHtml(s) {
  return s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
}

/** @param {string} s */
function escAttr(s) {
  return escHtml(s).replace(/"/g, "&quot;");
}

/**
 * @param {{ title: string, description: string, date: Date, slug: string }[]} posts
 * @returns {string}
 */
function buildIndex(posts) {
  let cards = "";
  const blogPosts = [];
  for (const post of posts) {
    const isoDate = post.date.toISOString().split("T")[0];
    const displayDate = post.date.toLocaleDateString("fr-FR", {
      year: "numeric",
      month: "long",
      day: "numeric",
    });
    cards += `
        <a class="post-card" href="/blog/${post.slug}">
          <time datetime="${isoDate}">${displayDate}</time>
          <h2>${escHtml(post.title)}</h2>
          <p>${escHtml(post.description)}</p>
        </a>`;
    blogPosts.push({
      "@type": "BlogPosting",
      headline: post.title,
      url: `https://nutsiq.com/blog/${post.slug}`,
      datePublished: isoDate,
    });
  }

  const jsonLd = JSON.stringify(
    {
      "@context": "https://schema.org",
      "@type": "Blog",
      name: "Blog NutsIQ — Stratégie poker et analyse de leaks",
      url: "https://nutsiq.com/blog/",
      publisher: { "@type": "Organization", name: "NutsIQ" },
      blogPost: blogPosts,
    },
    null,
    2,
  );
  const jsonLdTag = `<script type="application/ld+json">\n${jsonLd}\n    </script>`;

  const emptyState =
    posts.length === 0
      ? '<p class="empty">Aucun article pour le moment. Reviens bientôt !</p>'
      : "";

  return `<!doctype html>
<html lang="fr">
  <head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
    <title>Blog — Stratégie poker, leaks et outils | NutsIQ</title>
    <meta name="description" content="Articles de stratégie poker : analyse de leaks, push/fold, cotes du pot, profiling adversaires. Conseils pour joueurs de MTT et cash game." />
    <meta name="theme-color" content="#0b1411" />
    <link rel="canonical" href="https://nutsiq.com/blog/" />
    <link rel="alternate" hreflang="fr" href="https://nutsiq.com/blog/" />
    <link rel="alternate" hreflang="en" href="https://nutsiq.com/en/blog/" />
    <link rel="alternate" hreflang="es" href="https://nutsiq.com/es/blog/" />
    <link rel="alternate" hreflang="x-default" href="https://nutsiq.com/blog/" />
    <link rel="icon" type="image/svg+xml" href="/favicon.svg" />
    <link rel="apple-touch-icon" href="/assets/apple-touch-icon.png" />
    <link rel="manifest" href="/site.webmanifest" />
    <link rel="preconnect" href="https://app.nutsiq.com" />
    <meta property="og:type" content="website" />
    <meta property="og:site_name" content="NutsIQ" />
    <meta property="og:title" content="Blog NutsIQ — Stratégie poker et analyse de leaks" />
    <meta property="og:description" content="Articles de stratégie poker : analyse de leaks, push/fold, cotes du pot, profiling adversaires." />
    <meta property="og:image" content="https://nutsiq.com/assets/og.png" />
    <meta property="og:locale" content="fr_FR" />
    <meta name="twitter:card" content="summary_large_image" />
    <link rel="alternate" type="application/rss+xml" title="Blog NutsIQ" href="/blog/feed.xml" />
    ${jsonLdTag}
    <link rel="preload" href="/fonts/sora-latin-wght-normal.woff2" as="font" type="font/woff2" crossorigin />
    <link rel="preload" href="/fonts/ibm-plex-sans-latin-wght-normal.woff2" as="font" type="font/woff2" crossorigin />
    <style>
      @font-face { font-family: "Sora Variable"; src: url("/fonts/sora-latin-wght-normal.woff2") format("woff2"); font-weight: 100 800; font-display: swap; }
      @font-face { font-family: "IBM Plex Sans Variable"; src: url("/fonts/ibm-plex-sans-latin-wght-normal.woff2") format("woff2"); font-weight: 100 700; font-display: swap; }

      :root {
        color-scheme: dark;
        --felt: #0b1411; --felt-raised: #0f1a16; --felt-high: #1b2b24;
        --ink: #ecf2ee; --ink-2: #a9b8b0; --ink-3: #87978e;
        --gold: #e9b949; --gold-hi: #f3ca68; --on-gold: #1a1405;
        --line: rgb(214 236 224 / 0.1); --line-strong: rgb(214 236 224 / 0.18);
        --gold-wash: rgb(233 185 73 / 0.12); --gold-glow: rgb(233 185 73 / 0.35);
        --felt-light: rgb(31 77 56 / 0.55);
        --display: "Sora Variable", "Sora", "IBM Plex Sans Variable", system-ui, sans-serif;
        --body: "IBM Plex Sans Variable", "IBM Plex Sans", system-ui, -apple-system, "Segoe UI", sans-serif;
        --radius-sm: 6px; --radius-md: 10px; --radius-lg: 16px;
      }

      * { box-sizing: border-box; }
      html { scroll-behavior: smooth; }
      body {
        margin: 0;
        background: radial-gradient(900px 520px at 70% -120px, var(--felt-light), transparent 70%), var(--felt);
        color: var(--ink);
        font: 400 1.0625rem/1.6 var(--body);
        -webkit-font-smoothing: antialiased;
        overflow-x: clip;
      }
      a { color: inherit; text-decoration: none; }
      :focus-visible { outline: 2px solid var(--gold-hi); outline-offset: 3px; }
      h1, h2 { margin: 0; font-family: var(--display); line-height: 1.15; letter-spacing: -0.025em; text-wrap: balance; }
      p { margin: 0; }
      .wrap { width: 100%; max-width: 72rem; margin-inline: auto; padding-inline: max(16px, 4vw); }
      .eyebrow { color: var(--gold); font-size: 0.78rem; font-weight: 600; letter-spacing: 0.12em; text-transform: uppercase; }

      .btn { display: inline-flex; gap: 0.5rem; align-items: center; justify-content: center; min-height: 2.75rem; padding: 0 1.25rem; border: 1px solid transparent; border-radius: var(--radius-md); font: 600 0.95rem/1 var(--body); text-decoration: none; white-space: nowrap; cursor: pointer; transition: box-shadow 240ms cubic-bezier(0.2,0,0,1), border-color 140ms, background-color 140ms; }
      .btn--gold { background: linear-gradient(180deg, var(--gold-hi), var(--gold)); color: var(--on-gold); box-shadow: inset 0 1px 0 rgb(255 255 255 / 0.3), 0 1px 2px rgb(0 0 0 / 0.3); }
      .btn--gold:hover { box-shadow: inset 0 1px 0 rgb(255 255 255 / 0.3), 0 0 0 1px var(--gold-glow), 0 8px 28px var(--gold-glow); }

      .top { position: sticky; top: env(safe-area-inset-top, 0px); z-index: 10; border-bottom: 1px solid var(--line); background: rgb(11 20 17 / 0.78); backdrop-filter: blur(14px); }
      .top .wrap { display: flex; gap: 1.5rem; align-items: center; min-height: 4rem; }
      .top nav { display: flex; gap: 1.5rem; margin-left: auto; font-size: 0.95rem; }
      .top nav a { color: var(--ink-2); }
      .top nav a:hover { color: var(--ink); }
      .brand { display: inline-flex; gap: 0.55rem; align-items: center; font: 700 1.35rem/1 var(--display); letter-spacing: -0.02em; }
      .brand b { color: var(--gold); font-weight: inherit; }
      .brand svg { width: 1.35rem; height: 1.35rem; }
      .top .actions { display: flex; gap: 0.75rem; align-items: center; }
      .signin { color: var(--ink-2); font-size: 0.95rem; }

      .hero { padding-block: clamp(3rem, 6vw, 5rem) clamp(2rem, 4vw, 3rem); }
      .hero h1 { font-size: clamp(2rem, 5vw, 3rem); font-weight: 700; }
      .hero h1 em { color: var(--gold); font-style: normal; }
      .hero .lede { max-width: 42rem; margin-top: 0.75rem; color: var(--ink-2); font-size: 1.05rem; }

      .posts { display: grid; gap: 1.25rem; max-width: 48rem; padding-bottom: clamp(3rem, 6vw, 5rem); }
      .post-card { display: block; padding: 1.5rem 1.75rem; border: 1px solid var(--line-strong); border-radius: var(--radius-lg); background: rgb(22 36 30 / 0.35); transition: border-color 200ms, box-shadow 200ms; }
      .post-card:hover { border-color: var(--gold-glow); box-shadow: 0 8px 32px rgb(0 0 0 / 0.2); }
      .post-card time { display: block; color: var(--ink-3); font-size: 0.85rem; margin-bottom: 0.5rem; }
      .post-card h2 { font-size: 1.2rem; font-weight: 600; line-height: 1.3; }
      .post-card p { color: var(--ink-2); font-size: 0.95rem; margin-top: 0.5rem; line-height: 1.55; }
      .empty { color: var(--ink-3); font-size: 1rem; padding: 2rem 0; }

      footer { padding-block: 2.5rem 3rem; border-top: 1px solid var(--line); color: var(--ink-3); font-size: 0.88rem; }
      footer .wrap { display: grid; gap: 1.25rem; }
      footer .links { display: flex; flex-wrap: wrap; gap: 0.5rem 1.5rem; }
      footer a { color: var(--ink-2); }
      footer a:hover { color: var(--ink); }
      .responsible { max-width: 60rem; padding: 0.8rem 1rem; border: 1px solid var(--line); border-radius: var(--radius-md); }

      @media (max-width: 720px) { .signin { display: none; } }
      @media (prefers-reduced-motion: reduce) { html { scroll-behavior: auto; } * { transition: none !important; } }
    </style>
  </head>
  <body>
    <header class="top">
      <div class="wrap">
        <a class="brand" href="/" aria-label="NutsIQ, accueil">
          <svg viewBox="0 0 22 22" aria-hidden="true">
            <g fill="#e9b949">
              <rect x="16" y="0" width="6" height="6" rx="1.25" />
              <rect x="8" y="8" width="6" height="6" rx="1.25" />
              <rect x="16" y="8" width="6" height="6" rx="1.25" />
              <rect x="0" y="16" width="6" height="6" rx="1.25" />
              <rect x="8" y="16" width="6" height="6" rx="1.25" />
              <rect x="16" y="16" width="6" height="6" rx="1.25" />
            </g>
            <g fill="#ecf2ee" fill-opacity="0.14">
              <rect x="0" y="0" width="6" height="6" rx="1.25" />
              <rect x="8" y="0" width="6" height="6" rx="1.25" />
              <rect x="0" y="8" width="6" height="6" rx="1.25" />
            </g>
          </svg>
          <span>Nuts<b>IQ</b></span>
        </a>
        <nav>
          <a href="/">Accueil</a>
          <a href="/outils.html">Outils</a>
          <a href="/blog/">Blog</a>
        </nav>
        <div class="actions">
          <a class="signin" href="https://app.nutsiq.com/sign-in">Se connecter</a>
          <a class="btn btn--gold" href="https://app.nutsiq.com/sign-in">Essayer gratuitement</a>
        </div>
      </div>
    </header>

    <main>
      <section class="hero">
        <div class="wrap">
          <p class="eyebrow">Blog</p>
          <h1>Stratégie poker &amp; <em>analyse de jeu</em></h1>
          <p class="lede">Leaks, cotes du pot, profiling, push/fold… des articles concrets pour progresser en MTT et cash game.</p>
        </div>
      </section>

      <section class="wrap">
        <div class="posts">${cards}${emptyState}
        </div>
      </section>
    </main>

    <footer>
      <div class="wrap">
        <div class="links">
          <span>© 2026 NutsIQ</span>
          <a href="/">Accueil</a>
          <a href="/outils.html">Outils</a>
          <a href="/blog/">Blog</a>
          <a href="/mentions-legales.html">Mentions légales</a>
          <a href="/cgv.html">Conditions de vente</a>
          <a href="https://app.nutsiq.com/privacy">Confidentialité</a>
          <a href="/partners/kit-clubs-associations.html">Partenaires</a>
        </div>
        <p class="responsible">
          Réservé aux plus de 18 ans. Jouer comporte des risques : endettement,
          isolement, dépendance. Pour être aidé, appelle le 09 74 75 13 13
          (appel non surtaxé). NutsIQ est un outil d'analyse indépendant, sans
          lien avec les rooms de poker dont il lit les historiques.
        </p>
      </div>
    </footer>
  </body>
</html>`;
}
