---
title: "Comment importer ses mains Winamax dans NutsIQ"
description: "Tutoriel complet pour exporter ton historique de mains Winamax et l'importer dans NutsIQ. Trouve tes fichiers, crée le .zip, analyse tes leaks en 3 minutes."
date: 2026-11-17
slug: importer-mains-winamax
image: assets/og.png
translations: [en, es]
---

Tu joues sur Winamax et tu veux enfin savoir ce que tes mains révèlent sur ton jeu ? Ce tutoriel te guide pas à pas : où trouver tes fichiers d'historique sur ton PC, comment les préparer, et comment les charger dans NutsIQ pour obtenir une analyse complète de tes leaks en quelques minutes.

## Pourquoi importer ses mains ?

Quand tu joues en ligne, chaque main est enregistrée automatiquement par le client poker. Ces fichiers — les **hand histories** — contiennent tout : tes cartes, tes mises, les actions de tes adversaires, le résultat de chaque pot.

Importés dans un outil d'analyse, ils permettent de faire ce qu'il est impossible de faire à la table : prendre du recul, mesurer des centaines de situations, et identifier tes **erreurs récurrentes** (les leaks) avec des données fiables.

Sans cette analyse, tu travailles à l'aveugle. Tu penses corriger ton c-bet parce que tu te souviens d'un coup où tu t'es fait floater — mais tu ne sais pas si c'est un vrai problème systématique ou un biais de mémoire.

## Étape 1 : trouver ton historique de mains Winamax sur ton PC

Winamax stocke automatiquement tes mains dans un dossier dédié sur ton ordinateur. Sur Windows, le chemin par défaut est :

```
C:\Users\[ton-nom-d'utilisateur]\Documents\Winamax\accounts\[ton-pseudo]\history\
```

Dans ce dossier, tu trouveras des sous-dossiers organisés par type de jeu :

- **tournaments/** — tes tournois MTT et Spin & Go
- **cash-game/** — tes parties en cash game

Chaque fichier est un `.txt` dont le nom correspond à une session de jeu. Par exemple :

```
20261105_CashGame_no-limit-hold-em_1-2.txt
20261106_Tournament_no-limit-hold-em_id8273641.txt
```

**Sur Mac**, le chemin est différent si tu utilises Winamax via Wine ou CrossOver — consulte la documentation de ton émulateur pour localiser le dossier `Documents\Winamax`.

**Astuce** : si tu ne trouves pas le dossier, ouvre le client Winamax, va dans **Réglages → Général → Dossier historique** pour voir le chemin exact configuré sur ta machine.

## Étape 2 : sélectionner les fichiers à importer

Tu n'es pas obligé d'importer toutes tes mains d'un coup. Voici quelques recommandations :

**Volume minimum utile** : 500 à 1 000 mains pour obtenir des statistiques fiables sur ton VPIP, PFR et c-bet. En dessous, les chiffres sont trop volatils pour conclure quoi que ce soit.

**Volume idéal** : entre 2 000 et 10 000 mains. Au-delà, l'analyse reste pertinente mais les améliorations de stats marginales diminuent.

**Par format** : importe séparément tes mains de tournois et de cash game. Mélanger les deux fausserait les références (un stack de 20 BB en fin de tournoi n'a rien à voir avec un stack de 100 BB en cash).

Sélectionne tous les fichiers `.txt` du dossier qui t'intéresse, puis compresse-les en un seul fichier `.zip`.

Sur Windows : sélection multiple → clic droit → **Compresser dans un fichier ZIP**.
Sur Mac : sélection multiple → clic droit → **Compresser les éléments**.

## Étape 3 : importer le .zip dans NutsIQ

Une fois ton `.zip` prêt, l'import dans NutsIQ prend moins d'une minute.

1. **Connecte-toi** à [app.nutsiq.com](https://app.nutsiq.com/sign-in)
2. Depuis le tableau de bord, clique sur **Importer des mains** (ou va dans la section Tournois / Cash Game selon ton format)
3. **Fais glisser ton .zip** dans la zone de dépôt, ou clique pour parcourir tes fichiers
4. NutsIQ parse automatiquement tous les fichiers contenus dans le zip et te confirme le nombre de mains importées
5. L'analyse est disponible immédiatement

L'import est incrémental : si tu importe le même fichier deux fois, les mains dupliquées ne sont pas comptées en double.

---

**Prêt à analyser tes premières mains ?**

[Essayer NutsIQ gratuitement — analyse tes 500 premières mains sans carte bancaire](https://app.nutsiq.com/sign-in)

---

## Ce que NutsIQ fait de tes mains

Une fois importées, NutsIQ calcule automatiquement un large panel de statistiques et les compare aux références de ton niveau.

### Détection de leaks

L'analyse de leaks est la fonctionnalité centrale. NutsIQ identifie les **déviations significatives** entre tes stats et les benchmarks :

- **VPIP / PFR trop élevés ou trop bas** par position (BTN, CO, MP, EP, SB, BB)
- **Fold to 3-bet excessif** — si tu fold plus de 65 % face aux 3-bets, les bons joueurs vont te voler systématiquement
- **C-bet flop trop mécanique** — c-beter 90 % du temps c'est donner de l'information gratuite à tes adversaires
- **Limp preflop** — décelé dès que ton VPIP dépasse ton PFR de plus de 8 points
- **Défense de big blind insuffisante** — tu laisses des steal profitables sans défense

Chaque leak est présenté avec sa sévérité, le nombre d'opportunités dans ton sample, et les spots précis où il apparaît.

### Statistiques par format

Si tu joues plusieurs formats (MTT, Spin & Go, cash game NL), NutsIQ segmente l'analyse. Un fold-to-3bet de 60 % est acceptable en cash game ; il devient critique en MTT dès que les blindes augmentent et que les stacks deviennent courts.

Pour calibrer ta stratégie en fonction de ta profondeur de stack, nos outils de calcul peuvent t'aider indépendamment de l'import :

- [Calculatrice d'equity](/outils/equity.html) — évalue l'équité de ta main face à un range donné
- [Calculatrice de pot odds](/outils/pot-odds.html) — vérifie si un call est mathématiquement correct selon le pot et le bet
- [Calculatrice push/fold](/outils/push-fold.html) — détermine les ranges optimaux de push et fold selon ta taille de stack

### Coaching IA personnalisé

Quand NutsIQ détecte un leak, tu peux déclencher un **debrief IA** pour ce leak spécifique. Le coach IA — basé sur Claude d'Anthropic — ne te dit pas juste "ton c-bet est trop élevé". Il t'explique :

- **Dans quels spots** tu dois réduire ta fréquence (boards multiway, texture sèche vs mouillée)
- **Pourquoi** ce leak est coûteux dans ton contexte (niveau de buy-in, format, stack sizes courants)
- **Des ajustements concrets** : viser 55-65 % de c-bet flop en heads-up, environ 35-40 % en multiway

Le coaching s'appuie sur tes vraies stats, pas sur un cours générique. Si tu c-bet trop sur les boards secs, le coach te le dira. Si ton problème est spécifiquement en position de big blind hors position, l'analyse le pointera.

## NutsIQ supporte aussi Betclic, PMU, PokerStars et Unibet

Si tu joues sur plusieurs rooms, bonne nouvelle : NutsIQ lit les formats d'historique de toutes les grandes plateformes françaises et internationales.

**Rooms supportées :**

- **Winamax** — MTT, Spin & Go, cash game (NL Hold'em, PLO)
- **Betclic** — MTT et cash game
- **PMU Poker** — MTT et cash game
- **PokerStars** — MTT (incluant les Spin & Go)
- **Unibet** — MTT et cash game

Le processus d'import est identique pour toutes les rooms : tu localises ton dossier d'historique, tu sélectionnes les fichiers `.txt`, tu les zippe, et tu déposes le `.zip` dans NutsIQ.

**Pour Betclic**, le dossier se trouve généralement dans :

```
C:\Users\[utilisateur]\Documents\Betclic\history\
```

**Pour PokerStars**, cherche dans :

```
C:\Users\[utilisateur]\AppData\Local\PokerStars\HandHistory\[ton-pseudo]\
```

## Que faire après l'import ?

Une fois ton analyse disponible, ne te noie pas dans les chiffres. Voici la méthode efficace :

### 1. Regarde d'abord les leaks classés par sévérité

NutsIQ classe tes leaks du plus coûteux au moins coûteux. Commence par le premier de la liste. C'est lui qui te coûte le plus de chips, c'est lui que tu dois corriger en priorité.

### 2. Lance un debrief IA sur ce leak

Le debrief te donnera des recommandations concrètes sur comment corriger ce pattern spécifique dans ton jeu. Prends des notes, et travaille cet ajustement pendant 2-3 semaines.

### 3. Importe tes nouvelles mains régulièrement

L'analyse de leaks n'est pas un événement ponctuel, c'est un cycle. Import tes mains chaque semaine ou après chaque grosse session. NutsIQ conserve l'historique de tes stats pour te montrer ta **progression dans le temps**.

Un leak que tu corriges disparaît progressivement de tes stats — c'est la meilleure preuve que ton travail paie.

### 4. Utilise les outils complémentaires

Après le coaching IA, les calculs concrets t'aident à ancrer les concepts :

- Si ton leak est un **fold-to-3bet excessif**, utilise la [calculatrice d'equity](/outils/equity.html) pour comprendre à quel point tes mains tiennent bien face à un range de 3-bet standard
- Si ton leak est un **mauvais call en river**, la [calculatrice de pot odds](/outils/pot-odds.html) te donnera l'habitude de calculer rapidement le break-even de tes calls

## Questions fréquentes

**L'import écrase-t-il mes données précédentes ?**
Non. NutsIQ fusionne les nouvelles mains avec les existantes. Les mains déjà importées sont détectées et ignorées pour éviter les doublons. Tu peux importer autant de fois que tu veux sans risque.

**Winamax enregistre-t-il toutes mes mains automatiquement ?**
Oui, par défaut. L'enregistrement est activé dès l'installation du client. Si tu joues depuis plusieurs années, tu as potentiellement des milliers de mains disponibles dans ton dossier history — c'est une mine d'or pour une analyse rétrospective.

**Faut-il garder le client Winamax ouvert pendant l'import ?**
Non. Les fichiers `.txt` sont écrits sur le disque en temps réel pendant tes sessions, et restent accessibles en dehors du client. Tu peux fermer Winamax, zipper tes fichiers et les importer dans NutsIQ à tout moment.

**Mes données sont-elles privées ?**
NutsIQ traite tes hand histories uniquement pour te fournir ton analyse personnelle. Tes données ne sont pas partagées avec des tiers, et les mains importées ne permettent d'identifier aucun adversaire par son pseudo complet.

## Résumé : les 3 étapes

1. **Localise** tes fichiers dans `Documents\Winamax\accounts\[pseudo]\history\`, sélectionne les `.txt`, et crée un `.zip`
2. **Importe** le `.zip` dans NutsIQ par drag & drop depuis ton tableau de bord
3. **Analyse** tes leaks, lance le coaching IA sur le plus coûteux, et reviens régulièrement

L'import prend moins de 2 minutes. L'analyse est immédiate. Ce qui prend du temps, c'est de corriger ses leaks — mais au moins, tu sais sur quoi travailler.
