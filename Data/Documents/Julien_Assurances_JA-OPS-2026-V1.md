# JULIEN ASSURANCES — Référentiel Opérationnel Sinistres (JA-OPS-2026-V1)

> **MENTION IMPORTANTE** : Référentiel **100 % fictif et non contractuel** conçu exclusivement pour les démonstrations IA locale (Copilot+ PC / Foundry Local). Aucune décision juridique définitive, aucun virement et aucun envoi de prestataire ne sont déclenchés par cette simulation.

---

## PARTIE A — Gouvernance, Règles Transverses & Conformité

| Clause | Intitulé | Règle Opérationnelle |
| :--- | :--- | :--- |
| **A01** | Hiérarchie contractuelle | Les conditions particulières priment sur les dispositions générales. Si la formule ou une option indispensable manque, conclure **À CONFIRMER** (ne jamais supposer la couverture). |
| **A02** | Validité temporelle | Le fait générateur doit survenir pendant la période de validité du contrat. Un sinistre antérieur à la date d'effet entraîne un **NON PRIS EN CHARGE**. Une déclaration tardive déclenche une vérification sans refus automatique. |
| **A03** | Preuves proportionnées | Justificatifs adaptés au risque : photos datées, constat amiable, factures d'achat, devis de réparation, dépôt de plainte (vol), diagnostic technique (fuite, surtension). |
| **A04** | Décision motivée | Toute orientation doit citer les clauses applicables, distinguer les faits établis des points à vérifier, mentionner les réserves et indiquer la prochaine étape. |
| **A05** | Évaluation & Expertise | Séparer les dommages imputables au sinistre des dommages préexistants, de l'usure normale ou du défaut d'entretien. Expertise requise au-delà des seuils ou en cas de doute technique. |
| **A06 / D07** | Sécurité & Urgence d'abord | En présence d'une fuite active (couper l'eau), d'un incendie, d'un blessé ou d'un véhicule immobilisé sur voie rapide, rappeler d'abord les consignes de sécurité. Ne jamais affirmer qu'un dépanneur ou un virement est déjà parti. |
| **A07** | Confidentialité & IA Locale | Traitement 100 % local sur le PC (NPU/GPU/CPU), minimisation des données personnelles et pseudonymisation avant tout transfert externe éventuel. |
| **A08** | Non-invention stricte | Si une formule, option, franchise, plafond ou montant manque dans le dossier, répondre explicitement **« information non disponible »** et conclure **À CONFIRMER** sans jamais inventer de chiffre. |

### Les 4 Statuts Officiels de Qualification
1. **`PRIS_EN_CHARGE_EN_PRINCIPE`** (`PRIS EN CHARGE (simulation)`) — Garantie et conditions documentées, aucune exclusion identifiée, sous réserve de réception des pièces définitives (`D06`).
2. **`NON_PRIS_EN_CHARGE`** (`NON PRIS EN CHARGE (simulation)`) — Exclusion explicite ou garantie absente de la formule souscrite, avec citation exacte des clauses (`D05`).
3. **`A_CONFIRMER`** (`À CONFIRMER`) — Information essentielle manquante (formule, justificatif, circonstances), expertise nécessaire ou escalade vers gestionnaire spécialisé (`D08`).
4. **`HORS_PERIMETRE`** (`HORS PÉRIMÈTRE`) — Risque ou demande en dehors du périmètre Auto / Habitation de Julien Assurances.

---

## PARTIE B — Assurance Automobile (`B01` à `B12`)

### Formules Auto (`B01`)
- **`AUTO BASE`** : Responsabilité Civile (`B02`), Défense-Recours, Assistance accident 0 km (`B08`), Garantie conducteur 100 000 € (`B09`).
- **`AUTO ÉQUILIBRE`** : Auto Base + Bris de glace (`B03`), Vol (`B04`), Incendie (`B05`), Événements climatiques (`B07`), Garantie conducteur 300 000 €. Assistance panne 0 km en option.
- **`AUTO PREMIUM`** : Auto Équilibre + Dommages tous accidents (`B06`), Assistance panne 0 km + Véhicule de remplacement (`B08` : 5j panne, 12j accident, 20j vol), Garantie conducteur 750 000 €.

### Garanties, Franchises, Plafonds & Exclusions Auto
| Clause | Garantie | Formules | Franchise | Plafond / Conditions & Exclusions clés |
| :--- | :--- | :--- | :---: | :--- |
| **B02** | Responsabilité Civile (RC) | Toutes | 0 € | Couvre uniquement les dommages causés aux **tiers**, jamais le véhicule de l'assuré. |
| **B03** | Bris de glace | ÉQUILIBRE, PREMIUM | **0 €** (réparation) / **75 €** (remplacement) | Pare-brise, lunette arrière, vitres latérales, toit vitré d'origine. **Exclus : optiques/phares, écrans, rétroviseurs.** |
| **B04** | Vol & Tentative | ÉQUILIBRE, PREMIUM | **350 €** | Vol véhicule / pièces fixées d'origine avec dépôt de plainte sous 2 jours ouvrés. **Effets personnels exclus** sauf option `CONTENU AUTO` (**plafond 1 500 €, franchise 150 €**). |
| **B05** | Incendie & Explosion | ÉQUILIBRE, PREMIUM | **300 €** | Incendie accidentel, explosion, foudre. **Exclu : panne électrique sans combustion.** |
| **B06** | Dommages tous accidents | PREMIUM uniquement | **450 €** | Collision avec tiers, sortie de route, choc animalier, même responsable. **Exclus : usure, panne mécanique, rayures préexistantes.** |
| **B07** | Événements climatiques | ÉQUILIBRE, PREMIUM | **250 €** | Grêle, tempête / chute de branche, neige exceptionnelle. |
| **B08** | Assistance & Remplacement | Accident 0 km : Toutes ; Panne 0 km : PREMIUM (opt. ÉQUILIBRE) | 0 € | **Remorquage plafonné à 220 €**. Véhicule de remplacement en PREMIUM uniquement (5j panne / 12j accident / 20j vol). |
| **B09** | Garantie conducteur | BASE (100k€), ÉQ. (300k€), PREM. (750k€) | 0 € | Dommages corporels du conducteur. **Escalade gestionnaire corporel obligatoire (`D08`).** |
| **B10** | Exclusions Auto | Toutes | — | Faute intentionnelle, compétition non déclarée, usure (ex. batterie vieillissante), panne mécanique isolée, transport rémunéré non déclaré, dommages préexistants. Alcool/stupéfiants : analyse juridique spécifique (RC tiers jamais refusée automatiquement). |
| **B11** | Valeur & Indemnisation | Option `VALEUR MAJORÉE` | — | +15 % sur valeur à dire d'expert, plafonné à +3 000 € (expertise préalable obligatoire). |
| **B12** | Délais indicatifs | Toutes | — | 5 jours ouvrés (accident, bris de glace) ; 2 jours ouvrés (vol). |

---

## PARTIE C — Assurance Multirisque Habitation (`C01` à `C13`)

### Formules & Capitaux Mobilier (`C01`, `C02`)
- **`HABITATION ESSENTIELLE`** : RC vie privée (`C09`), Incendie (`C04`), Dégât des eaux (`C03`), Climatiques de base (`C08`). **Plafond mobilier : 25 000 €.** *(Sans Vol, sans Bris de glace immobilier, sans Dommages électriques, sans Recherche de fuite, sans Hébergement.)*
- **`HABITATION CONFORT`** : Essentielle + Vol avec effraction (`C05`), Bris de glace immobilier (`C06`), Dommages électriques (`C07`), Recherche de fuite jusqu'à **500 €** (`C03`). **Plafond mobilier : 50 000 €.** Option `HÉBERGEMENT` : 70 €/nuit max 7 nuits (`C10`).
- **`HABITATION SÉRÉNITÉ`** : Confort + Objets de valeur déclarés (**sous-plafond 10 000 €**, `C02`), Recherche de fuite jusqu'à **1 200 €** (`C03`), Hébergement temporaire **90 €/nuit max 15 nuits** (`C10`). **Plafond mobilier : 80 000 €.**

### Garanties, Franchises, Plafonds & Exclusions Habitation
| Clause | Garantie | Formules | Franchise | Plafond / Conditions & Exclusions clés |
| :--- | :--- | :--- | :---: | :--- |
| **C03** | Dégât des eaux | Toutes | **180 €** *(0 € recherche fuite)* | Fuite soudaine canalisation intérieure, débordement, infiltration garantie. **Réparation du tuyau / appareil à l'origine de la fuite EXCLUE.** Recherche de fuite : exclue en ESSENTIELLE, **500 €** en CONFORT, **1 200 €** en SÉRÉNITÉ. |
| **C04** | Incendie & Fumée | Toutes | **250 €** | Incendie accidentel, fumée. **Exclus : brûlures superficielles sans flamme** (ex. marque de casserole chaude). |
| **C05** | Vol Habitation | CONFORT, SÉRÉNITÉ | **250 €** | Cambriolage avec **effraction caractérisée** + dépôt de plainte. **Exclus : vol sans effraction, espèces/numéraire.** Bijoux/objets de valeur non déclarés ➔ **À CONFIRMER**. |
| **C06** | Bris de glace immobilier | CONFORT, SÉRÉNITÉ | **90 €** | Fenêtres fixes, baies vitrées, portes vitrées. **Exclus : écrans TV, vaisselle, verre de mobilier amovible, rayures.** |
| **C07** | Dommages électriques | CONFORT, SÉRÉNITÉ | **150 €** | Surtension avérée. **Plafond 3 000 € par sinistre.** *(Ex. 4 200 € ➔ min(4 200, 3 000) − 150 = 2 850 €).* **Exclue : panne interne / usure.** |
| **C08** | Événements climatiques | Toutes | **300 €** | Tempête, grêle, poids de la neige. **Exclus : infiltrations chroniques, défaut d'entretien de toiture (`C11`).** |
| **C09** | RC Vie privée | Toutes | **100 €** (matériel) | Dommages accidentels causés aux **tiers**. **Exclus : biens propres de l'assuré.** |
| **C10** | Hébergement temporaire | SÉRÉNITÉ (opt. CONFORT) | **0 €** | SÉRÉNITÉ : **90 €/nuit × 15 nuits max**. CONFORT + option : **70 €/nuit × 7 nuits max**. Absent en ESSENTIELLE. |
| **C11** | Exclusions Habitation | Toutes | — | Usure normale, défaut d'entretien, faute intentionnelle, vice connu non réparé, vol sans effraction, activité professionnelle non déclarée. |
| **C12** | Vétusté mobilier | Toutes (sauf opt. `VALEUR À NEUF`) | — | **10 % par année révolue, plafonnée à 60 %** *(ex. 4 ans = 40 %, 12 ans = 60 % max)*. La franchise s'applique après vétusté. |
| **C13** | Sinistres multiples & voisinage | Toutes | — | Séparer dommages propres (`C03`) et recours / RC voisinage (`C09`). Constat amiable dégât des eaux obligatoire. Résidence secondaire : vérifier désignation aux conditions particulières. |

---

## PARTIE D — Escalade, Contrôle Humain & Contrat d'Audit (`D01–D10`)

- **Escalade obligatoire (`D08`)** : Dommages corporels, responsabilité contestée, suspicion de fraude, litige juridique, sinistre majeur (> 15 000 €) ou perte totale, cumul/conflit de clauses, sinistre multi-parties / voisinage.
- **Communication assuré (`D09`)** : Ton empathique, clair, transparent sur les pièces attendues et le caractère indicatif de la pré-qualification (validation humaine requise `D10`).
- **Calcul déterministe (`F03`)** : Tout chiffrage d'indemnité, plafond, vétusté et franchise est calculé par un moteur de règles déterministe local, jamais inventé par le modèle de langage.
