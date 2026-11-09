// @ts-check

/**
 * HTML-escape a string.
 * @param {string} s
 * @returns {string}
 */
export function esc(s) {
  const d = document.createElement("div");
  d.textContent = s;
  return d.innerHTML;
}

/**
 * Shorten a table name for display.
 * "ACCELERATOR(1169257027)#0026" → "ACCELERATOR #26"
 * @param {string} name
 * @returns {string}
 */
export function shortenTableName(name) {
  return name
    .replace(/\([^)]+\)/, "")
    .replace(/#0*(\d+)/, "#$1")
    .trim();
}

/**
 * Format a chip amount as a compact string.
 * @param {number} amount
 * @returns {string}
 */
export function formatChips(amount) {
  if (amount >= 1000000) return `${(amount / 1000000).toFixed(1)}M`;
  if (amount >= 10000) return `${(amount / 1000).toFixed(0)}k`;
  if (amount >= 1000) return `${(amount / 1000).toFixed(1)}k`;
  return amount.toLocaleString("fr-FR");
}

/**
 * Human-readable relative time.
 * @param {number} ts timestamp
 * @returns {string}
 */
export function timeAgo(ts) {
  const s = Math.floor((Date.now() - ts) / 1000);
  if (s < 60) return "à l'instant";
  const m = Math.floor(s / 60);
  if (m < 60) return `il y a ${m}min`;
  const h = Math.floor(m / 60);
  return `il y a ${h}h`;
}
