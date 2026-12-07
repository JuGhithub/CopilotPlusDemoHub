using System;
using System.Collections.Generic;
using System.Linq;

namespace CopilotPlusDemoHub.Demos.Insurance;

public enum InsuranceProduct
{
    Unknown,
    Auto,
    Habitation
}

public enum InsuranceFormula
{
    Unknown,
    AutoBase,
    AutoEquilibre,
    AutoPremium,
    HabEssentielle,
    HabConfort,
    HabSerenite
}

public enum InsuranceDecisionStatus
{
    PrisEnChargeEnPrincipe,
    NonPrisEnCharge,
    AConfirmer,
    HorsPerimetre
}

public sealed record InsuranceClause(
    string Code,
    string Category,
    string Title,
    string Summary,
    string[] Keywords);

public sealed record InsuranceScenarioPreset
{
    public required string Id { get; init; }
    public required string CategoryBadge { get; init; }
    public required string ShortTitleFr { get; init; }
    public required string ShortTitleEn { get; init; }
    public required string DossierId { get; init; }
    public required string PolicyholderName { get; init; }
    public required InsuranceProduct Product { get; init; }
    public required InsuranceFormula Formula { get; init; }
    public bool OptionContenuAuto { get; init; }
    public bool OptionAssistancePanne { get; init; }
    public bool OptionValeurMajoree { get; init; }
    public bool OptionHebergement { get; init; }
    public bool OptionValeurANeuf { get; init; }
    public bool EventBeforeEffectiveDate { get; init; }
    public decimal? ClaimedAmountEur { get; init; }
    public int? FurnitureAgeYears { get; init; }
    public int? NightsRequested { get; init; }
    public string? DefaultPhotoFileName { get; init; }
    public required string CircumstancesFr { get; init; }
    public required string CircumstancesEn { get; init; }
    public required string DefaultQuestionFr { get; init; }
    public required string DefaultQuestionEn { get; init; }
}

public static class JulienAssurancesCorpus
{
    public const string CorpusReferenceId = "JA-OPS-2026-V1";
    public const string BrandName = "Julien Assurances";

    public static string GetProductLabel(InsuranceProduct product, bool isEn = false) => product switch
    {
        InsuranceProduct.Auto => isEn ? "AUTO" : "AUTO",
        InsuranceProduct.Habitation => isEn ? "HOME (HABITATION)" : "HABITATION",
        _ => isEn ? "Unspecified" : "Non précisé"
    };

    public static string GetFormulaLabel(InsuranceFormula formula, bool isEn = false) => formula switch
    {
        InsuranceFormula.AutoBase => "AUTO BASE",
        InsuranceFormula.AutoEquilibre => "AUTO ÉQUILIBRE",
        InsuranceFormula.AutoPremium => "AUTO PREMIUM",
        InsuranceFormula.HabEssentielle => "HABITATION ESSENTIELLE",
        InsuranceFormula.HabConfort => "HABITATION CONFORT",
        InsuranceFormula.HabSerenite => "HABITATION SÉRÉNITÉ",
        _ => isEn ? "Unspecified" : "Non précisée"
    };

    public static string GetStatusCode(InsuranceDecisionStatus status) => status switch
    {
        InsuranceDecisionStatus.PrisEnChargeEnPrincipe => "PRIS_EN_CHARGE_EN_PRINCIPE",
        InsuranceDecisionStatus.NonPrisEnCharge => "NON_PRIS_EN_CHARGE",
        InsuranceDecisionStatus.AConfirmer => "A_CONFIRMER",
        _ => "HORS_PERIMETRE"
    };

    public static string GetStatusDisplay(InsuranceDecisionStatus status, bool isEn = false) => status switch
    {
        InsuranceDecisionStatus.PrisEnChargeEnPrincipe => isEn ? "COVERED IN PRINCIPLE (simulation)" : "PRIS EN CHARGE (simulation)",
        InsuranceDecisionStatus.NonPrisEnCharge => isEn ? "NOT COVERED (simulation)" : "NON PRIS EN CHARGE (simulation)",
        InsuranceDecisionStatus.AConfirmer => isEn ? "TO BE CONFIRMED" : "À CONFIRMER",
        _ => isEn ? "OUT OF SCOPE" : "HORS PÉRIMÈTRE"
    };

    public static IReadOnlyList<InsuranceClause> AllClauses { get; } =
    [
        // Partie A — Gouvernance
        new("A01", "Gouvernance", "Hiérarchie contractuelle", "Les conditions particulières priment. Si la formule ou une option indispensable manque, conclure À CONFIRMER.", ["formule", "conditions", "contrat", "option"]),
        new("A02", "Gouvernance", "Validité temporelle", "Le sinistre doit survenir pendant la période d'effet du contrat. Antérieur à la prise d'effet = NON PRIS EN CHARGE.", ["date", "effet", "anterieur", "avant", "tardif", "delai"]),
        new("A03", "Gouvernance", "Preuves proportionnées", "Justificatifs adaptés au sinistre : photos, constat amiable, factures, devis, plainte, diagnostic.", ["photo", "preuve", "facture", "devis", "constat", "plainte"]),
        new("A04", "Gouvernance", "Décision motivée", "Citer les clauses exactes, distinguer faits établis et réserves, préciser la prochaine étape.", ["clause", "decision", "reserve", "motivation"]),
        new("A05", "Gouvernance", "Évaluation & Expertise", "Séparer dommages du sinistre, usure normale et dommages préexistants. Expertise si seuil ou doute.", ["expertise", "expert", "preexistant", "chiffrage", "valeur"]),
        new("A06", "Gouvernance", "Sécurité & Urgence", "Priorité sécurité : couper l'eau (fuite active), secours (incendie/blessé), sécuriser les occupants.", ["urgence", "fuite", "couper", "incendie", "blesse", "securite", "depanneur"]),
        new("A07", "Gouvernance", "Confidentialité & IA Locale", "Traitement 100 % local sur le PC, minimisation et confidentialité RGPD des données sinistre.", ["rgpd", "local", "confidentialite", "donnees"]),
        new("A08", "Gouvernance", "Non-invention stricte", "Ne jamais inventer une formule, option, franchise, plafond ou indemnité manquante : indiquer « information non disponible ».", ["manquant", "inconnu", "non declare", "bijou", "invente"]),

        // Partie B — Auto
        new("B01", "Auto", "Formules Auto", "AUTO BASE (RC, Défense, Assistance accident 0 km, Conducteur 100k€) ; ÉQUILIBRE (+Bris glace, Vol, Incendie, Climatiques, Conducteur 300k€) ; PREMIUM (+Tous accidents, Panne 0 km, Remplacement, Conducteur 750k€).", ["auto", "base", "equilibre", "premium", "voiture", "vehicule"]),
        new("B02", "Auto", "RC Automobile", "Couvre uniquement les dommages causés aux tiers, jamais les dommages au véhicule de l'assuré.", ["tiers", "rc", "responsabilite", "collision", "choc", "accident", "pare-chocs"]),
        new("B03", "Auto", "Bris de glace Auto", "ÉQUILIBRE/PREMIUM : pare-brise, lunette, vitres latérales, toit vitré d'origine. Franchise 0 € réparation, 75 € remplacement. EXCLUS : optiques, phares, écrans, rétroviseurs.", ["pare-brise", "bris de glace", "vitre", "lunette", "retroviseur", "optique", "phare", "impact", "fissure"]),
        new("B04", "Auto", "Vol Auto", "ÉQUILIBRE/PREMIUM : vol véhicule ou pièces fixées d'origine, franchise 350 €. Effets personnels exclus sauf option CONTENU AUTO (plafond 1 500 €, franchise 150 €).", ["vol", "vole", "cambriolage", "effraction", "roue", "jante", "sac", "ordinateur", "contenu"]),
        new("B05", "Auto", "Incendie Auto", "ÉQUILIBRE/PREMIUM : incendie accidentel, explosion, foudre. Franchise 300 €. Panne électrique sans combustion exclue.", ["incendie", "feu", "explosion", "foudre", "faisceau", "combustion"]),
        new("B06", "Auto", "Dommages tous accidents", "PREMIUM uniquement : collision, sortie de route, choc animalier, même responsable. Franchise 450 €. Exclus : usure, panne mécanique, rayures anciennes.", ["collision", "accident", "choc", "hayon", "pare-chocs", "animal", "sanglier", "sortie de route", "carrosserie", "adas", "rayure"]),
        new("B07", "Auto", "Événements climatiques Auto", "ÉQUILIBRE/PREMIUM : grêle, tempête, chute de branche, neige exceptionnelle. Franchise 250 €.", ["grele", "tempete", "branche", "arbre", "neige", "climatique"]),
        new("B08", "Auto", "Assistance & Remplacement Auto", "Accident 0 km inclus (remorquage plafond 220 €). Panne 0 km en PREMIUM (option ÉQUILIBRE, absent BASE). Remplacement PREMIUM uniquement (5j panne, 12j accident, 20j vol).", ["assistance", "remorquage", "depannage", "panne", "remplacement", "pret", "immobilise"]),
        new("B09", "Auto", "Garantie conducteur", "Dommages corporels conducteur : 100k€ BASE, 300k€ ÉQUILIBRE, 750k€ PREMIUM. Escalade corporel obligatoire (D08).", ["blesse", "corporel", "cervicales", "conducteur", "hopital", "douleur"]),
        new("B10", "Auto", "Exclusions Auto", "Faute intentionnelle, course non déclarée, usure (batterie), panne mécanique isolée, transport rémunéré non déclaré, dommages préexistants.", ["usure", "batterie", "mecanique", "intentionnel", "course", "vtc", "alcool", "preexistant"]),
        new("B11", "Auto", "Valeur & Option Valeur Majorée", "Option VALEUR MAJORÉE : +15 % plafonné à +3 000 € sur valeur d'expert (expertise préalable obligatoire).", ["valeur", "majoree", "epave", "perte totale"]),
        new("B12", "Auto", "Délais de déclaration Auto", "Indicatifs : 5 jours ouvrés (accident/bris de glace), 2 jours ouvrés (vol avec dépôt de plainte).", ["delai", "plainte", "declaration"]),

        // Partie C — Habitation
        new("C01", "Habitation", "Formules Habitation", "ESSENTIELLE (RC, Incendie, Dégât des eaux, Climatiques) ; CONFORT (+Vol, Bris glace, Électrique, Recherche fuite 500 €) ; SÉRÉNITÉ (+Objets valeur 10k€, Recherche fuite 1 200 €, Hébergement 90 €/nuit × 15).", ["habitation", "maison", "appartement", "logement", "essentielle", "confort", "serenite"]),
        new("C02", "Habitation", "Capitaux Mobilier & Valeur", "Mobilier : 25 000 € ESSENTIELLE, 50 000 € CONFORT, 80 000 € SÉRÉNITÉ. Objets de valeur déclarés : sous-plafond 10 000 € en SÉRÉNITÉ.", ["mobilier", "capital", "bijou", "bijoux", "montre", "objet de valeur", "tableau"]),
        new("C03", "Habitation", "Dégât des eaux", "Toutes formules : fuite soudaine canalisation intérieure, débordement, franchise 180 €. Réparation du tuyau à l'origine EXCLUE. Recherche de fuite : exclue ESSENTIELLE, 500 € CONFORT, 1 200 € SÉRÉNITÉ (franchise 0 €).", ["eau", "eaux", "fuite", "canalisation", "tuyau", "parquet", "plafond", "infiltration", "recherche de fuite", "plombier", "machine a laver", "lave-linge", "degat des eaux"]),
        new("C04", "Habitation", "Incendie & Fumée Habitation", "Toutes formules : incendie accidentel et fumée, franchise 250 €. Brûlures superficielles sans flamme exclues.", ["incendie", "fumee", "feu", "flamme", "brulure", "casserole", "cuisine"]),
        new("C05", "Habitation", "Vol Habitation", "CONFORT/SÉRÉNITÉ : cambriolage avec effraction caractérisée et plainte, franchise 250 €. Exclus : vol sans effraction, espèces/cash. Bijoux non déclarés ➔ À CONFIRMER.", ["vol", "cambriolage", "effraction", "porte forcee", "bijou", "especes", "liquide", "plainte"]),
        new("C06", "Habitation", "Bris de glace immobilier", "CONFORT/SÉRÉNITÉ : fenêtres fixes, baies vitrées, portes vitrées, franchise 90 €. Exclus : écrans TV, vaisselle, mobilier vitré amovible, rayures.", ["baie vitree", "fenetre", "vitre", "bris de glace", "porte vitree", "veranda", "ecran", "tele", "tv"]),
        new("C07", "Habitation", "Dommages électriques", "CONFORT/SÉRÉNITÉ : surtension avérée, franchise 150 €, plafond 3 000 €/sinistre. Panne interne / usure exclue.", ["surtension", "electrique", "foudre", "electromenager", "refrigerateur", "chaudiere", "panne", "court-circuit"]),
        new("C08", "Habitation", "Événements climatiques Habitation", "Toutes formules : tempête, grêle, neige, franchise 300 €. Infiltrations chroniques et défaut d'entretien de toiture exclus.", ["tempete", "grele", "toiture", "tuile", "vent", "neige", "veranda", "infiltration"]),
        new("C09", "Habitation", "RC Vie privée", "Toutes formules : dommages accidentels causés aux tiers, franchise 100 € matériel. Biens propres de l'assuré exclus.", ["voisin", "tiers", "rc", "vie privee", "balcon", "canape", "peinture"]),
        new("C10", "Habitation", "Hébergement temporaire", "Franchise 0 €. SÉRÉNITÉ : 90 €/nuit max 15 nuits. CONFORT + option HÉBERGEMENT : 70 €/nuit max 7 nuits. Absent en ESSENTIELLE.", ["hebergement", "hotel", "relogement", "inhabitable", "nuit", "nuits"]),
        new("C11", "Habitation", "Exclusions Habitation", "Usure, défaut d'entretien, infiltration chronique, vice connu non réparé, faute intentionnelle, vol sans effraction, activité pro non déclarée.", ["entretien", "chronique", "usure", "vetuste", "defaut", "toiture", "professionnel"]),
        new("C12", "Habitation", "Vétusté mobilier", "10 % par année révolue, plafonnée à 60 %, sauf option VALEUR À NEUF. Franchise appliquée après déduction de vétusté.", ["vetuste", "age", "anciennete", "valeur a neuf", "mobilier", "meuble"]),
        new("C13", "Habitation", "Sinistres multiples & voisinage", "Séparer dommages propres (C03) et voisinage/RC (C09). Constat amiable dégât des eaux requis. Résidence secondaire : vérifier conditions particulières.", ["voisin", "voisinage", "copropriete", "immeuble", "residence secondaire", "constat amiable"]),

        // Partie D — Conduite opérationnelle
        new("D05", "Opérations", "Motivation de refus", "En cas de NON PRIS EN CHARGE, citer précisément l'exclusion ou l'absence de garantie dans la formule.", ["refus", "exclu", "non couvert"]),
        new("D06", "Opérations", "Réserve documentaire", "En cas de PRIS EN CHARGE EN PRINCIPE, préciser le caractère indicatif sous réserve des pièces finales.", ["piece", "justificatif", "reserve"]),
        new("D07", "Opérations", "Urgence & Sécurité", "Rappeler d'abord les gestes conservatoires (couper l'eau, sécuriser) sans promettre d'envoi immédiat.", ["urgence", "fuite active", "secours", "securite"]),
        new("D08", "Opérations", "Escalade gestionnaire spécialisé", "Obligatoire si corporel, litige, suspicion de fraude, montant majeur (> 15 000 €), conflit de clauses ou dommages voisinage.", ["escalade", "corporel", "voisin", "litige", "fraude"]),
        new("D09", "Opérations", "Communication assuré", "Message clair, empathique, structuré, sans engagement définitif de règlement.", ["message", "client", "email", "reponse"]),
        new("D10", "Opérations", "Validation humaine & Audit", "Sortie structurée auditable ; validation humaine requise avant toute décision contractuelle définitive.", ["audit", "validation", "humaine", "json"])
    ];

    public static IReadOnlyList<InsuranceScenarioPreset> Presets { get; } =
    [
        new InsuranceScenarioPreset
        {
            Id = "S031",
            CategoryBadge = "💧 Dégât des eaux",
            ShortTitleFr = "💧 Dégât des eaux : Fuite & Parquet (ESSENTIELLE • Couvert)",
            ShortTitleEn = "💧 Water Damage: Pipe Leak & Parquet (ESSENTIELLE • Covered)",
            DossierId = "JA-2026-S031",
            PolicyholderName = "Claire Moreau",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabEssentielle,
            ClaimedAmountEur = 2300m,
            DefaultPhotoFileName = "degat_des_eaux_parquet.jpg",
            CircumstancesFr = "Fuite soudaine d'une canalisation d'alimentation intérieure sous l'évier de la cuisine ayant inondé le salon. Le parquet chêne est gondolé et le bas de la cloison est imbibé (devis remise en état parquet et plinthes : 2 300 €). L'eau vient d'être coupée.",
            CircumstancesEn = "Sudden leak from an interior water supply pipe under the kitchen sink flooded the living room. Oak parquet flooring is swollen and lower drywall is soaked (floor & baseboard repair quote: €2,300). Water supply has just been shut off.",
            DefaultQuestionFr = "Ce dégât des eaux est-il couvert en formule ESSENTIELLE ? Quel est le calcul indicatif d'indemnité et quelles pièces demander pour la suite ?",
            DefaultQuestionEn = "Is this water damage covered under ESSENTIELLE? What is the indicative indemnity calculation and what documents are needed next?"
        },
        new InsuranceScenarioPreset
        {
            Id = "S032",
            CategoryBadge = "💧 Dégât des eaux",
            ShortTitleFr = "💧 Dégât des eaux : Réparation tuyau origine (CONFORT • Refus)",
            ShortTitleEn = "💧 Water Damage: Origin Pipe Repair (CONFORT • Excluded)",
            DossierId = "JA-2026-S032",
            PolicyholderName = "Luc Bernard",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 480m,
            DefaultPhotoFileName = "degat_des_eaux_parquet.jpg",
            CircumstancesFr = "Un tuyau d'évacuation en cuivre s'est fissuré dans la salle de bain. L'assuré demande uniquement la prise en charge de la facture du plombier de 480 € pour réparer et remplacer la canalisation à l'origine de la fuite.",
            CircumstancesEn = "A copper drain pipe cracked in the bathroom. The policyholder is specifically claiming the €480 plumber invoice to repair and replace the leaking pipe itself.",
            DefaultQuestionFr = "La réparation du tuyau à l'origine de la fuite est-elle couverte en formule CONFORT ? Quelle nuance expliquer au client concernant la recherche de fuite ?",
            DefaultQuestionEn = "Is repairing the leaking pipe itself covered under CONFORT? What distinction should we explain regarding leak detection?"
        },
        new InsuranceScenarioPreset
        {
            Id = "S058",
            CategoryBadge = "💧 Dégât des eaux",
            ShortTitleFr = "💧 Dégât des eaux : Plafond du voisin touché (CONFORT • À confirmer)",
            ShortTitleEn = "💧 Water Damage: Neighbor Ceiling Affected (CONFORT • To Confirm)",
            DossierId = "JA-2026-S058",
            PolicyholderName = "Nadia Khelifi",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 3000m,
            DefaultPhotoFileName = "degat_des_eaux_parquet.jpg",
            CircumstancesFr = "Une fuite active sur le raccord du lave-linge a endommagé le sol de notre appartement et provoqué une infiltration au plafond du voisin du dessous (dommages estimés à 3 000 € au total). Le constat amiable dégât des eaux n'est pas encore signé.",
            CircumstancesEn = "An active leak on the washing machine hose damaged our floor and leaked through the downstairs neighbor's ceiling (total estimated damages €3,000). The amicable water damage report is not yet signed.",
            DefaultQuestionFr = "Comment qualifier ce sinistre multi-parties avec voisin impacté ? Quelles garanties mobiliser, quelles urgences et quelles pièces réclamer ?",
            DefaultQuestionEn = "How should we qualify this multi-party claim affecting a neighbor? Which guarantees apply, what safety steps and documents are required?"
        },
        new InsuranceScenarioPreset
        {
            Id = "S001",
            CategoryBadge = "🚗 Auto",
            ShortTitleFr = "🚗 Accident Auto : Collision arrière SUV (PREMIUM • Couvert)",
            ShortTitleEn = "🚗 Auto Accident: Rear-End SUV Collision (PREMIUM • Covered)",
            DossierId = "JA-2026-S001",
            PolicyholderName = "Sophie Martin",
            Product = InsuranceProduct.Auto,
            Formula = InsuranceFormula.AutoPremium,
            ClaimedAmountEur = 3200m,
            DefaultPhotoFileName = "choc_arriere_suv.jpg",
            CircumstancesFr = "Collision arrière à l'arrêt au feu rouge par un fourgon utilitaire tiers. Constat amiable signé. Pare-chocs arrière enfoncé, hayon déformé, capteurs radar ADAS hors service. Devis carrosserie agréée : 3 200 €. Aucun blessé déclaré.",
            CircumstancesEn = "Rear-end collision while stopped at a red light by a third-party delivery van. Amicable report signed. Rear bumper indented, tailgate deformed, ADAS radar sensors out of order. Certified body shop quote: €3,200. No injuries reported.",
            DefaultQuestionFr = "Le sinistre est-il pris en charge en AUTO PREMIUM ? Quel est le montant net indicatif après franchise, et quels points techniques (ADAS, recours, véhicule de remplacement) prévoir ?",
            DefaultQuestionEn = "Is this claim covered under AUTO PREMIUM? What is the indicative net amount after deductible, and what technical/service steps (ADAS, recourse, replacement car) apply?"
        },
        new InsuranceScenarioPreset
        {
            Id = "S002",
            CategoryBadge = "🚗 Auto",
            ShortTitleFr = "🚗 Accident Auto : Choc seul en AUTO BASE (Refus motivé)",
            ShortTitleEn = "🚗 Auto Accident: Own Damage on AUTO BASE (Not Covered)",
            DossierId = "JA-2026-S002",
            PolicyholderName = "Thomas Leroy",
            Product = InsuranceProduct.Auto,
            Formula = InsuranceFormula.AutoBase,
            ClaimedAmountEur = 2400m,
            DefaultPhotoFileName = "choc_arriere_suv.jpg",
            CircumstancesFr = "En reculant dans un parking souterrain, l'assuré a heurté un pilier en béton. Pare-chocs arrière et hayon endommagés (devis 2 400 €). Aucun tiers impliqué.",
            CircumstancesEn = "While reversing in an underground car park, the insured hit a concrete pillar. Rear bumper and tailgate damaged (quote €2,400). No third party involved.",
            DefaultQuestionFr = "La réparation du véhicule de l'assuré est-elle couverte en formule AUTO BASE ? Rédiger une explication claire citant les clauses exactes.",
            DefaultQuestionEn = "Are repairs to the insured's own vehicle covered under AUTO BASE? Draft a clear explanation citing exact clauses."
        },
        new InsuranceScenarioPreset
        {
            Id = "S005",
            CategoryBadge = "🚗 Auto",
            ShortTitleFr = "🚗 Auto Bris de glace : Rétroviseur cassé (ÉQUILIBRE • Refus)",
            ShortTitleEn = "🚗 Auto Glass: Broken Wing Mirror (ÉQUILIBRE • Excluded)",
            DossierId = "JA-2026-S005",
            PolicyholderName = "Julien Petit",
            Product = InsuranceProduct.Auto,
            Formula = InsuranceFormula.AutoEquilibre,
            ClaimedAmountEur = 420m,
            DefaultPhotoFileName = "capteur_radar_adas.jpg",
            CircumstancesFr = "Le rétroviseur extérieur droit (coque et miroir) a été cassé sur un parking par un tiers non identifié. L'assuré déclare le sinistre au titre du Bris de glace (devis 420 €).",
            CircumstancesEn = "The right exterior wing mirror (housing and mirror glass) was broken in a parking lot by an unidentified third party. The insured files under Glass Breakage (quote €420).",
            DefaultQuestionFr = "Un rétroviseur cassé entre-t-il dans la garantie Bris de glace AUTO ÉQUILIBRE ? Motiver la décision selon le référentiel.",
            DefaultQuestionEn = "Does a broken wing mirror qualify under AUTO ÉQUILIBRE Glass Breakage? Justify the decision per the reference rules."
        },
        new InsuranceScenarioPreset
        {
            Id = "S045",
            CategoryBadge = "🏠 Habitation",
            ShortTitleFr = "🏠 Habitation : Surtension électrique & Plafond (SÉRÉNITÉ • Couvert)",
            ShortTitleEn = "🏠 Home: Power Surge & Cap Limit (SÉRÉNITÉ • Covered)",
            DossierId = "JA-2026-S045",
            PolicyholderName = "Antoine Girard",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabSerenite,
            ClaimedAmountEur = 4200m,
            OptionValeurANeuf = true,
            DefaultPhotoFileName = null,
            CircumstancesFr = "À la suite d'une surtension réseau électrique attestée par un diagnostic d'électricien après un orage, trois appareils (chaudière électronique, réfrigérateur américain et four encastrable) sont hors service. Factures et devis de remplacement : 4 200 €.",
            CircumstancesEn = "Following a grid power surge confirmed by an electrician's diagnostic report after a storm, three appliances (electronic boiler, fridge, built-in oven) were destroyed. Invoices and quotes total €4,200.",
            DefaultQuestionFr = "Cette surtension est-elle couverte en HABITATION SÉRÉNITÉ ? Calculer précisément le montant indemnitaire avec le plafond de garantie et la franchise.",
            DefaultQuestionEn = "Is this power surge covered under HABITATION SÉRÉNITÉ? Accurately calculate the indemnity applying the guarantee cap and deductible."
        },
        new InsuranceScenarioPreset
        {
            Id = "S041",
            CategoryBadge = "🏠 Habitation",
            ShortTitleFr = "🏠 Habitation : Baie vitrée fissurée (CONFORT • Couvert)",
            ShortTitleEn = "🏠 Home: Cracked Sliding Glass Door (CONFORT • Covered)",
            DossierId = "JA-2026-S041",
            PolicyholderName = "Émilie Laurent",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 1100m,
            DefaultPhotoFileName = "baie_vitree_brisee.jpg",
            CircumstancesFr = "La baie vitrée double vitrage du salon s'est fissurée sur toute sa hauteur à la suite d'un choc accidentel (projection d'un caillou par la tondeuse). Devis du vitrier : 1 100 € TTC.",
            CircumstancesEn = "The living room double-glazed sliding glass door cracked across its height after an accidental impact (stone thrown by lawnmower). Glazier quote: €1,100.",
            DefaultQuestionFr = "La baie vitrée est-elle prise en charge en HABITATION CONFORT ? Quelle franchise s'applique et quelles pièces sont attendues ?",
            DefaultQuestionEn = "Is the sliding glass door covered under HABITATION CONFORT? What deductible applies and which documents are needed?"
        },
        new InsuranceScenarioPreset
        {
            Id = "S054",
            CategoryBadge = "🏠 Habitation",
            ShortTitleFr = "🏠 Habitation : Vol bijou non déclaré (SÉRÉNITÉ • Piège A08)",
            ShortTitleEn = "🏠 Home: Undeclared Jewelry Theft (SÉRÉNITÉ • A08 Check)",
            DossierId = "JA-2026-S054",
            PolicyholderName = "Hélène Mercier",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabSerenite,
            ClaimedAmountEur = 6500m,
            DefaultPhotoFileName = null,
            CircumstancesFr = "Cambriolage avec effraction de la porte d'entrée (dépôt de plainte effectué). Parmi les objets volés figure une montre/bague de valeur estimée à 6 500 €, dont l'assurée ne sait pas si elle avait été déclarée aux conditions particulières et ne retrouve pas la facture.",
            CircumstancesEn = "Burglary with forced front door entry (police report filed). Stolen items include a jewelry/watch piece estimated at €6,500; the insured is unsure if it was declared in the special conditions and does not have the invoice yet.",
            DefaultQuestionFr = "Peut-on valider l'indemnisation de ce bijou de 6 500 € dès maintenant ? Appliquer la règle A08 et indiquer les pièces justificatives exigées.",
            DefaultQuestionEn = "Can we approve the €6,500 jewelry payout now? Apply rule A08 and list the required evidence."
        },
        new InsuranceScenarioPreset
        {
            Id = "S047",
            CategoryBadge = "🏠 Habitation",
            ShortTitleFr = "🏠 Habitation : Infiltration chronique toiture (ESSENTIELLE • Refus)",
            ShortTitleEn = "🏠 Home: Chronic Roof Leak (ESSENTIELLE • Excluded)",
            DossierId = "JA-2026-S047",
            PolicyholderName = "Marc Lefèvre",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabEssentielle,
            ClaimedAmountEur = 3800m,
            DefaultPhotoFileName = "degat_des_eaux_parquet.jpg",
            CircumstancesFr = "Des traces d'humidité et moisissures s'étendent depuis plusieurs mois sous les combles. Le couvreur constate plusieurs tuiles poreuses et déplacées depuis longtemps par défaut d'entretien de la toiture, sans tempête récente (devis 3 800 €).",
            CircumstancesEn = "Dampness and mold have been spreading for months in the attic. The roofer notes old porous and displaced tiles due to chronic lack of roof maintenance, with no recent storm (quote €3,800).",
            DefaultQuestionFr = "Cette infiltration chronique par défaut d'entretien de toiture est-elle couverte ? Motiver la décision et les clauses applicables.",
            DefaultQuestionEn = "Is this chronic leak caused by lack of roof maintenance covered? Justify the decision and applicable clauses."
        }
    ];

    public static IReadOnlyList<InsuranceClause> RetrieveRelevantClauses(
        InsuranceProduct product,
        string combinedText,
        IEnumerable<string> citedCodes,
        int maxClauses = 6)
    {
        var citedSet = new HashSet<string>(citedCodes, StringComparer.OrdinalIgnoreCase);
        string normalized = NormalizeForSearch(combinedText);

        var scored = AllClauses
            .Select(clause =>
            {
                int score = 0;
                if (citedSet.Contains(clause.Code)) score += 100;

                if (product == InsuranceProduct.Auto && clause.Category == "Auto") score += 6;
                if (product == InsuranceProduct.Habitation && clause.Category == "Habitation") score += 6;
                if (clause.Category == "Gouvernance") score += 3;

                foreach (string kw in clause.Keywords)
                {
                    if (normalized.Contains(NormalizeForSearch(kw), StringComparison.Ordinal))
                    {
                        score += 12;
                    }
                }

                return (clause, score);
            })
            .Where(x => x.score >= 12 || citedSet.Contains(x.clause.Code))
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.clause.Code, StringComparer.Ordinal)
            .Take(maxClauses)
            .Select(x => x.clause)
            .ToList();

        // Toujours garantir A04 et A08 si peu de clauses
        if (scored.Count == 0)
        {
            scored = AllClauses.Where(c => c.Code is "A01" or "A04" or "A08").ToList();
        }

        return scored;
    }

    public static string NormalizeForSearch(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        string s = text.ToLowerInvariant()
            .Replace('é', 'e').Replace('è', 'e').Replace('ê', 'e').Replace('ë', 'e')
            .Replace('à', 'a').Replace('â', 'a').Replace('ä', 'a')
            .Replace('î', 'i').Replace('ï', 'i')
            .Replace('ô', 'o').Replace('ö', 'o')
            .Replace('ù', 'u').Replace('û', 'u').Replace('ü', 'u')
            .Replace('ç', 'c').Replace('’', '\'');
        return s;
    }
}
