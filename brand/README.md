# NutsIQ — Brand Kit

Kit de marque complet pour les réseaux sociaux, overlays stream et partage.

## Identité visuelle

### Nom

**NutsIQ** — "Nuts" (la meilleure main possible) + "IQ" (intelligence). Toujours écrit **Nuts**IQ avec IQ en gras ou en couleur accent.

### Mark

Une grille 3×3 (matrice de ranges poker), remplie en escalier ascendant — le progrès. Le poker est dans la structure, pas dans la décoration.

### Couleurs

| Rôle | Dark theme | Light theme | Usage |
|------|-----------|-------------|-------|
| **Accent (Gold)** | `#e9b949` | `#8a6400` | Marque, CTA, "IQ", éléments actifs |
| **Accent hover** | `#f3ca68` | `#745400` | Hover, focus |
| **Background** | `#0b1411` | `#eef3ef` | Fond principal |
| **Surface** | `#0f1a16` | `#f6f9f7` | Panneaux, cartes |
| **Surface élevée** | `#1b2b24` | `#ffffff` | Éléments surélevés |
| **Texte primaire** | `#ecf2ee` | `#10201a` | Corps de texte |
| **Texte secondaire** | `#a9b8b0` | `#43544c` | Sous-titres, légendes |
| **Texte muted** | `#87978e` | `#5d6e66` | Annotations discrètes |
| **Succès** | `#3ddc97` | `#12764d` | Profit, validation |
| **Danger** | `#ff6b6b` | `#b3303b` | Perte, erreur |
| **Info** | `#5fb3e6` | `#1f6fa8` | Information neutre |

**Principe :** "Tapis de nuit" — le feutre d'un card room la nuit. Surfaces vert-noir, or des jetons comme seul accent, panneaux vitrés flottant au-dessus du feutre.

### Typographie

| Usage | Police | Poids |
|-------|--------|-------|
| **Headings / display** | Space Grotesk Variable | 500–700 |
| **Corps** | Inter Variable | 400–600 |

### Espacement

Grille de 4px. Rayons : 6px (contrôles), 10px (cartes), 16px (panneaux).

---

## Contenu du kit

### Logos (`logo/`)

| Fichier | Description |
|---------|-------------|
| `nutsiq-horizontal-dark.svg` | Logo horizontal, fond sombre |
| `nutsiq-horizontal-light.svg` | Logo horizontal, fond clair |
| `nutsiq-icon-dark.svg` | Icône seule, fond sombre |
| `nutsiq-icon-light.svg` | Icône seule, fond clair |
| `nutsiq-icon-mono-white.svg` | Icône monochrome blanche (transparent) |
| `nutsiq-icon-mono-black.svg` | Icône monochrome noire (transparent) |

### Réseaux sociaux (`social/`)

| Fichier | Dimensions | Plateforme |
|---------|-----------|------------|
| `twitter-banner.svg` | 1500 × 500 | Twitter / X |
| `linkedin-banner.svg` | 1584 × 396 | LinkedIn |
| `youtube-banner.svg` | 2560 × 1440 | YouTube (safe zone centrée) |
| `avatar-dark.svg` | 400 × 400 | Toutes plateformes (dark) |
| `avatar-light.svg` | 400 × 400 | Toutes plateformes (light) |

### Overlays stream (`overlays/`)

| Fichier | Dimensions | Usage |
|---------|-----------|-------|
| `webcam-frame.svg` | 1920 × 1080 | Cadre webcam 480×360 en bas à gauche + barre inférieure |
| `lower-third.svg` | 1920 × 200 | Bandeau d'identification joueur avec stats |
| `starting-soon.svg` | 1920 × 1080 | Écran d'attente avant stream |
| `brb.svg` | 1920 × 1080 | Écran de pause |

### Open Graph (`og/`)

| Fichier | Dimensions | Usage |
|---------|-----------|-------|
| `og-default.svg` | 1200 × 630 | Partage réseaux sociaux (meta og:image) |

---

## Export PNG

Les fichiers sont en SVG pour la qualité et l'éditabilité. Pour exporter en PNG :

```bash
# Avec Inkscape
inkscape logo/nutsiq-horizontal-dark.svg -w 880 -h 192 -o logo/nutsiq-horizontal-dark.png

# Avec rsvg-convert (librsvg)
rsvg-convert -w 1500 -h 500 social/twitter-banner.svg > social/twitter-banner.png

# Avec Chrome headless
chrome --headless --screenshot --window-size=1500,500 social/twitter-banner.svg
```

## Personnalisation

- **Overlays** : les textes "PSEUDO", "ROI 42%", etc. dans `lower-third.svg` sont des placeholders à éditer.
- **Tagline** : "Trouve tes leaks. Joue tes nuts." peut être remplacée par la version anglaise "Find your leaks. Play your nuts." selon la cible.
- **Fonts** : les SVG importent Space Grotesk via Google Fonts. Pour un rendu offline, installer les polices localement.

## Règles d'utilisation

- Toujours maintenir un espace libre autour du logo égal à la taille d'une cellule du mark.
- Ne pas modifier les proportions du mark ni le sens de l'escalier.
- Sur fond coloré, utiliser la version monochrome.
- Le gold (`#e9b949`) est réservé à l'accent de marque ; ne pas l'utiliser pour du texte courant.
