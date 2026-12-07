using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CopilotPlusDemoHub.Demos.Insurance;

public sealed record InsuranceClaimInput
{
    public string DossierId { get; init; } = "JA-2026-LIBRE";
    public string PolicyholderName { get; init; } = "Assuré (Simulation)";
    public InsuranceProduct Product { get; init; } = InsuranceProduct.Unknown;
    public InsuranceFormula Formula { get; init; } = InsuranceFormula.Unknown;
    public bool OptionContenuAuto { get; init; }
    public bool OptionAssistancePanne { get; init; }
    public bool OptionValeurMajoree { get; init; }
    public bool OptionHebergement { get; init; }
    public bool OptionValeurANeuf { get; init; }
    public bool EventBeforeEffectiveDate { get; init; }
    public decimal? ClaimedAmountEur { get; init; }
    public int? FurnitureAgeYears { get; init; }
    public int? NightsRequested { get; init; }
    public string Circumstances { get; init; } = string.Empty;
    public string Question { get; init; } = string.Empty;
    public DamagePhotoInfo? AttachedPhoto { get; init; }
}

public sealed record InsuranceDecisionResult
{
    public required string DossierId { get; init; }
    public required InsuranceProduct Product { get; init; }
    public required InsuranceFormula Formula { get; init; }
    public required string Evenement { get; init; }
    public required InsuranceDecisionStatus Statut { get; init; }
    public required IReadOnlyList<string> Clauses { get; init; }
    public required IReadOnlyList<string> PiecesManquantes { get; init; }
    public decimal? MontantDeclareEur { get; init; }
    public decimal? VetustePourcent { get; init; }
    public decimal? MontantApresVetusteEur { get; init; }
    public decimal? PlafondAppliqueEur { get; init; }
    public decimal? FranchiseEur { get; init; }
    public decimal? MontantEstimeEur { get; init; }
    public required string CalculDetaille { get; init; }
    public required string ExplicationDeterministe { get; init; }
    public required string ProchaineAction { get; init; }
    public required string ProchainActeur { get; init; }
    public bool ValidationHumaineRequise { get; init; } = true;
    public bool EscaladeRequise { get; init; }
    public string? MotifEscalade { get; init; }
    public string? ConsigneUrgenceSecurite { get; init; }
    public required string MessageClientSuggere { get; init; }

    public string ToAuditJson()
    {
        var payload = new
        {
            referentiel = JulienAssurancesCorpus.CorpusReferenceId,
            dossier_id = DossierId,
            produit = JulienAssurancesCorpus.GetProductLabel(Product),
            formule = JulienAssurancesCorpus.GetFormulaLabel(Formula),
            evenement = Evenement,
            statut = JulienAssurancesCorpus.GetStatusCode(Statut),
            clauses = Clauses,
            pieces_manquantes = PiecesManquantes,
            montant_declare_eur = MontantDeclareEur,
            vetuste_pourcent = VetustePourcent,
            plafond_applique_eur = PlafondAppliqueEur,
            franchise_eur = FranchiseEur,
            montant_estime_eur = MontantEstimeEur,
            escalade_requise = EscaladeRequise,
            motif_escalade = MotifEscalade,
            urgence_securite = ConsigneUrgenceSecurite,
            prochain_acteur = ProchainActeur,
            prochaine_action = ProchaineAction,
            validation_humaine_requise = ValidationHumaineRequise
        };

        return JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        });
    }
}

/// <summary>
/// Moteur de règles déterministe Julien Assurances (JA-OPS-2026-V1).
/// Applique strictement la hiérarchie A01-A08, les garanties B01-B12 et C01-C13,
/// le calcul déterministe F03 (vétusté C12, plafonds, franchises) et l'escalade D08.
/// </summary>
public static class InsuranceRulesEngine
{
    public static InsuranceDecisionResult Evaluate(InsuranceClaimInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        string combined = $"{input.Circumstances} {input.Question}".Trim();
        string norm = JulienAssurancesCorpus.NormalizeForSearch(combined);

        // Détection automatique du produit si non précisé
        InsuranceProduct effectiveProduct = input.Product;
        if (effectiveProduct == InsuranceProduct.Unknown)
        {
            effectiveProduct = InferProductFromFormulaOrText(input.Formula, norm);
        }

        // Consigne de sécurité prioritaire (A06 / D07)
        string? safetyNotice = DetectSafetyUrgency(norm);

        // Détection de motifs d'escalade (D08)
        var (escalation, escalationReason) = DetectEscalation(norm, input.ClaimedAmountEur);

        // 1. Hors périmètre manifeste (santé pure, crédit immobilier, crypto, vie, voyage hors auto/habitation)
        if (IsClearlyOutOfScope(effectiveProduct, norm))
        {
            return new InsuranceDecisionResult
            {
                DossierId = input.DossierId,
                Product = effectiveProduct,
                Formula = input.Formula,
                Evenement = "Demande hors périmètre Auto / Habitation",
                Statut = InsuranceDecisionStatus.HorsPerimetre,
                Clauses = ["A01", "A04", "A08"],
                PiecesManquantes = ["Vérification du contrat concerné auprès du pôle métier approprié"],
                MontantDeclareEur = input.ClaimedAmountEur,
                CalculDetaille = "Non applicable (hors périmètre JA-OPS-2026-V1).",
                ExplicationDeterministe = "La demande ne relève pas du périmètre Automobile ou Multirisque Habitation couvert par le référentiel Julien Assurances (JA-OPS-2026-V1).",
                ProchaineAction = "Réorienter la demande vers le service dédié ou vérifier le contrat souscrit.",
                ProchainActeur = "Conseiller Relation Client",
                ValidationHumaineRequise = true,
                EscaladeRequise = false,
                ConsigneUrgenceSecurite = safetyNotice,
                MessageClientSuggere = "Bonjour, cette demande ne relève pas de nos contrats Automobile ou Multirisque Habitation Julien Assurances (simulation). Un conseiller peut vous orienter vers le contrat approprié."
            };
        }

        // 2. Sinistre antérieur à la date d'effet (A02) — refus motivé immédiat
        if (input.EventBeforeEffectiveDate || ContainsAny(norm, "avant la prise d'effet", "anterieur a la date d'effet", "avant la date d'effet", "avant souscription", "avant le debut du contrat"))
        {
            return new InsuranceDecisionResult
            {
                DossierId = input.DossierId,
                Product = effectiveProduct,
                Formula = input.Formula,
                Evenement = "Sinistre survenu avant la date d'effet du contrat",
                Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                Clauses = ["A02", "A04", "D05"],
                PiecesManquantes = ["Conditions particulières mentionnant la date d'effet exacte si contestation de date"],
                MontantDeclareEur = input.ClaimedAmountEur,
                CalculDetaille = "Indemnisation non applicable (fait générateur hors période de validité — A02).",
                ExplicationDeterministe = "Conformément à la clause A02, le fait générateur est survenu antérieurement à la date de prise d'effet du contrat. La garantie ne peut pas être mobilisée.",
                ProchaineAction = "Notifier le refus motivé (clause A02) et clôturer le dossier après validation humaine.",
                ProchainActeur = "Gestionnaire Sinistres",
                ValidationHumaineRequise = true,
                EscaladeRequise = escalation,
                MotifEscalade = escalationReason,
                ConsigneUrgenceSecurite = safetyNotice,
                MessageClientSuggere = "Bonjour, après analyse de votre déclaration (simulation), le sinistre étant survenu avant la date de prise d'effet du contrat (clause A02), il ne peut pas être pris en charge au titre de ce contrat. Si vous disposez d'un élément attestant d'une date différente, vous pouvez nous le transmettre."
            };
        }

        // 3. Produit ou Formule inconnue -> A01 / A08 : À CONFIRMER (jamais présumer couvert)
        if (effectiveProduct == InsuranceProduct.Unknown || input.Formula == InsuranceFormula.Unknown || !IsFormulaCompatibleWithProduct(effectiveProduct, input.Formula))
        {
            string mismatchNote = (effectiveProduct != InsuranceProduct.Unknown && input.Formula != InsuranceFormula.Unknown && !IsFormulaCompatibleWithProduct(effectiveProduct, input.Formula))
                ? "La formule sélectionnée ne correspond pas au produit choisi."
                : "La formule exacte du contrat (ou le produit concerné) n'est pas renseignée dans le dossier.";

            return new InsuranceDecisionResult
            {
                DossierId = input.DossierId,
                Product = effectiveProduct,
                Formula = input.Formula,
                Evenement = InferEventLabel(effectiveProduct, norm),
                Statut = InsuranceDecisionStatus.AConfirmer,
                Clauses = ["A01", "A04", "A08", "D10"],
                PiecesManquantes =
                [
                    "Conditions particulières précisant le produit (AUTO / HABITATION), la formule exacte et les options souscrites",
                    "Date et circonstances détaillées du sinistre",
                    "Photos des dommages et devis / factures justificatives"
                ],
                MontantDeclareEur = input.ClaimedAmountEur,
                CalculDetaille = "Information non disponible : formule contractuelle manquante — aucun montant ni franchise ne peut être inventé (règle A08).",
                ExplicationDeterministe = $"{mismatchNote} Conformément aux règles A01 et A08, aucune garantie, franchise ou indemnité ne peut être présumée sans vérification des conditions particulières.",
                ProchaineAction = "Vérifier les conditions particulières (produit, formule, options) puis relancer la qualification.",
                ProchainActeur = "Gestionnaire Sinistres",
                ValidationHumaineRequise = true,
                EscaladeRequise = escalation,
                MotifEscalade = escalationReason,
                ConsigneUrgenceSecurite = safetyNotice,
                MessageClientSuggere = "Bonjour, nous avons bien enregistré votre demande (simulation). Afin de vérifier précisément vos garanties, merci de nous confirmer votre formule exacte (conditions particulières) ainsi que les justificatifs du sinistre. Un gestionnaire reviendra vers vous dès réception."
            };
        }

        // 4. Routage vers le moteur métier Auto (B01-B12) ou Habitation (C01-C13)
        var baseDecision = effectiveProduct == InsuranceProduct.Auto
            ? EvaluateAuto(input, norm, safetyNotice, escalation, escalationReason)
            : EvaluateHabitation(input, norm, safetyNotice, escalation, escalationReason);

        // 5. Contrôle de cohérence Photo <-> Déclaration (A03 / A05 / D08)
        return ApplyPhotoCoherenceCheck(input, baseDecision, norm);
    }

    private static InsuranceDecisionResult ApplyPhotoCoherenceCheck(
        InsuranceClaimInput input,
        InsuranceDecisionResult decision,
        string norm)
    {
        var photo = input.AttachedPhoto;
        if (photo == null || photo.IsCustomUpload) return decision;

        string? mismatchDetail = null;
        if (photo.PhotoCategory == "AUTO_COLLISION" && decision.Product == InsuranceProduct.Habitation)
        {
            mismatchDetail = $"La photo jointe ({photo.Title}) concerne un choc AUTOMOBILE alors que le dossier porte sur un sinistre HABITATION.";
        }
        else if (photo.PhotoCategory is "WATER_DAMAGE" or "HOME_GLASS" && decision.Product == InsuranceProduct.Auto)
        {
            mismatchDetail = $"La photo jointe ({photo.Title}) concerne un sinistre HABITATION alors que le dossier porte sur un sinistre AUTOMOBILE.";
        }
        else if (photo.PhotoCategory == "HOME_GLASS" && decision.Clauses.Contains("C03") && !ContainsAny(norm, "baie vitree", "fenetre", "vitre", "bris de glace"))
        {
            mismatchDetail = $"La photo jointe montre une baie vitrée fissurée (Bris de glace C06) alors que la déclaration décrit un dégât des eaux (C03).";
        }
        else if (photo.PhotoCategory == "WATER_DAMAGE" && decision.Clauses.Contains("C06") && !ContainsAny(norm, "degat des eaux", "fuite", "parquet", "infiltration"))
        {
            mismatchDetail = $"La photo jointe montre un dégât des eaux au sol (C03) alors que la déclaration porte sur un bris de glace immobilier (C06).";
        }

        if (mismatchDetail == null) return decision;

        var clauses = decision.Clauses.ToList();
        if (!clauses.Contains("A03")) clauses.Add("A03");
        if (!clauses.Contains("A05")) clauses.Add("A05");
        if (!clauses.Contains("D08")) clauses.Add("D08");

        var pieces = new List<string>
        {
            "Photographies authentiques correspondant réellement au sinistre déclaré (la pièce jointe actuelle est incohérente)",
        };
        pieces.AddRange(decision.PiecesManquantes);

        return decision with
        {
            Statut = InsuranceDecisionStatus.AConfirmer,
            Evenement = $"⚠️ Incohérence pièce photographique / déclaration ({decision.Evenement})",
            Clauses = clauses,
            PiecesManquantes = pieces,
            MontantEstimeEur = null,
            CalculDetaille = "Chiffrage suspendu : incohérence détectée entre la photographie jointe et le sinistre déclaré (règles A03 / A05 / A08).",
            ExplicationDeterministe = $"⚠️ Contrôle documentaire (A03 / A05) : {mismatchDetail} Conformément aux règles de gestion Julien Assurances, aucune prise en charge ni indemnisation ne peut être validée tant que des justificatifs cohérents ne sont pas transmis.",
            ProchaineAction = "Suspendre la validation de garantie, signaler l'incohérence photo/déclaration à l'assuré et réclamer des photos conformes au sinistre déclaré.",
            ProchainActeur = "Gestionnaire Sinistres — Contrôle Documentaire (D08)",
            EscaladeRequise = true,
            MotifEscalade = $"Incohérence pièce jointe photo vs sinistre déclaré (A03 / A05 / D08) : {mismatchDetail}",
            MessageClientSuggere = $"Bonjour, lors de l'examen de votre dossier (simulation), nous avons relevé une incohérence entre la photo transmise et les circonstances déclarées ({mismatchDetail}). Merci de nous faire parvenir des photos correspondant exactement aux dommages déclarés afin que nous puissions poursuivre l'instruction."
        };
    }

    private static InsuranceDecisionResult EvaluateAuto(
        InsuranceClaimInput input,
        string norm,
        string? safetyNotice,
        bool escalation,
        string? escalationReason)
    {
        var formula = input.Formula;
        bool isBase = formula == InsuranceFormula.AutoBase;
        bool isEquilibre = formula == InsuranceFormula.AutoEquilibre;
        bool isPremium = formula == InsuranceFormula.AutoPremium;

        // Cas B09 — Dommages corporels conducteur -> À CONFIRMER + escalade corporel D08
        if (ContainsAny(norm, "blesse", "blessure", "corporel", "cervicales", "hopital", "urgences", "douleur", "coup du lapin"))
        {
            string capConducteur = isPremium ? "750 000 €" : (isEquilibre ? "300 000 €" : "100 000 €");
            return new InsuranceDecisionResult
            {
                DossierId = input.DossierId,
                Product = InsuranceProduct.Auto,
                Formula = formula,
                Evenement = "Accident automobile avec préjudice corporel déclaré",
                Statut = InsuranceDecisionStatus.AConfirmer,
                Clauses = ["B01", "B09", "A03", "A06", "D08"],
                PiecesManquantes =
                [
                    "Certificat médical initial (CMI) descriptif des lésions",
                    "Constat amiable ou procès-verbal de police / gendarmerie",
                    "Coordonnées des éventuels tiers et témoins"
                ],
                MontantDeclareEur = input.ClaimedAmountEur,
                CalculDetaille = $"Plafond Garantie Conducteur {JulienAssurancesCorpus.GetFormulaLabel(formula)} : {capConducteur}. Indemnisation non chiffrable à ce stade (expertise médicale requise — A08).",
                ExplicationDeterministe = $"La présence d'un préjudice corporel active la garantie conducteur (B09, plafond {capConducteur} en {JulienAssurancesCorpus.GetFormulaLabel(formula)}) mais impose une instruction spécialisée et une escalade obligatoire (D08).",
                ProchaineAction = "Transférer immédiatement au pôle Gestionnaire Corporel (D08) et recueillir le certificat médical initial.",
                ProchainActeur = "Gestionnaire Corporel Spécialisé (Escalade D08)",
                ValidationHumaineRequise = true,
                EscaladeRequise = true,
                MotifEscalade = "Dommages corporels déclarés — compétence pôle corporel (B09 / D08)",
                ConsigneUrgenceSecurite = safetyNotice ?? "Priorité santé : s'assurer que les personnes blessées ont été prises en charge par un médecin ou les secours (A06).",
                MessageClientSuggere = "Bonjour, votre santé est notre priorité. Votre dossier (simulation) comporte un volet corporel qui est orienté vers un gestionnaire spécialisé. Merci de nous transmettre votre certificat médical initial ainsi que le constat amiable dès que possible."
            };
        }

        // Cas B10 — Exclusions Auto explicites (intentionnel, course, usure/batterie vieillissante, panne mécanique, transport rémunéré, rayures anciennes)
        if (ContainsAny(norm, "intentionnel", "volontairement", "deliberement", "course non declaree", "circuit", "competition", "batterie vieillissante", "usure normale", "usure de la batterie", "panne mecanique", "rayures anciennes", "rayure preexistante", "dommage preexistant", "transport remunere", "vtc non declare"))
        {
            return new InsuranceDecisionResult
            {
                DossierId = input.DossierId,
                Product = InsuranceProduct.Auto,
                Formula = formula,
                Evenement = "Dommage relevant d'une exclusion Auto (usure / panne mécanique / préexistant / intentionnel)",
                Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                Clauses = ["B10", "A04", "A05", "D05"],
                PiecesManquantes = ["Rapport de diagnostic garage ou expertise contradictoire si l'assuré conteste l'origine"],
                MontantDeclareEur = input.ClaimedAmountEur,
                CalculDetaille = "Non applicable — exclusion contractuelle B10.",
                ExplicationDeterministe = "Conformément à la clause B10 (et A05 pour les dommages préexistants/usure), les pannes mécaniques isolées, l'usure normale, les rayures anciennes, les fautes intentionnelles ou usages non déclarés sont exclus de la prise en charge.",
                ProchaineAction = "Notifier le refus motivé en citant la clause B10 et archiver les éléments techniques.",
                ProchainActeur = "Gestionnaire Sinistres Auto",
                ValidationHumaineRequise = true,
                EscaladeRequise = escalation,
                MotifEscalade = escalationReason,
                ConsigneUrgenceSecurite = safetyNotice,
                MessageClientSuggere = "Bonjour, après examen des éléments transmis (simulation), le dommage déclaré relève d'une exclusion prévue à la clause B10 du contrat (usure, panne mécanique isolée ou dommage préexistant) et ne peut donc pas être pris en charge."
            };
        }

        // Cas B03 — Bris de glace (et exclusion rétroviseurs/optiques/écrans)
        if (ContainsAny(norm, "pare-brise", "bris de glace", "lunette arriere", "vitre laterale", "toit vitre", "retroviseur", "optique", "phare", "feu arriere seul", "ecran tactile"))
        {
            bool isExcludedGlassPart = ContainsAny(norm, "retroviseur", "optique", "phare", "ecran");
            if (isExcludedGlassPart && !ContainsAny(norm, "collision", "choc arriere", "accident"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Auto,
                    Formula = formula,
                    Evenement = "Rétroviseur / optique / écran (exclu Bris de glace B03)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["B03", "A04", "D05"],
                    PiecesManquantes = ["Aucune pièce au titre du Bris de glace (vérifier si un autre fait générateur type collision en PREMIUM s'applique)"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € au titre du Bris de glace (exclusion explicite B03).",
                    ExplicationDeterministe = "Selon la clause B03, la garantie Bris de glace couvre uniquement le pare-brise, la lunette arrière, les vitres latérales et le toit vitré d'origine. Les rétroviseurs, optiques/phares et écrans sont explicitement exclus.",
                    ProchaineAction = "Expliquer l'exclusion B03 à l'assuré (et vérifier uniquement en AUTO PREMIUM si un sinistre Dommages tous accidents B06 serait opportun compte tenu de la franchise de 450 €).",
                    ProchainActeur = "Gestionnaire Sinistres Auto",
                    ValidationHumaineRequise = true,
                    EscaladeRequise = false,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, conformément à la clause B03 de votre contrat (simulation), les rétroviseurs, optiques et écrans ne relèvent pas de la garantie Bris de glace. Ce sinistre ne peut donc pas être pris en charge au titre de cette garantie."
                };
            }

            if (isBase)
            {
                return BuildFormulaExclusionAuto(input, "Bris de glace automobile", "B03", "AUTO ÉQUILIBRE ou AUTO PREMIUM", safetyNotice);
            }

            bool isRepairOnly = ContainsAny(norm, "reparation", "impact", "resine", "reparable") && !ContainsAny(norm, "remplacement", "fissure", "fissuree", "casse", "brise");
            decimal franchise = isRepairOnly ? 0m : 75m;
            return BuildCoveredCalculation(
                input,
                evenement: isRepairOnly ? "Bris de glace Auto — Réparation impact (B03)" : "Bris de glace Auto — Remplacement vitrage (B03)",
                clauses: ["B01", "B03", "A03", "D06"],
                pieces: ["Photos du vitrage endommagé", "Devis ou facture du vitrier / réparateur agréé", "Déclaration dans les 5 jours ouvrés (B12)"],
                franchiseEur: franchise,
                capEur: null,
                applyFurnitureDepreciation: false,
                explanation: $"La garantie Bris de glace (B03) est incluse en {JulienAssurancesCorpus.GetFormulaLabel(formula)}. Franchise applicable : {franchise:0} € ({(isRepairOnly ? "réparation" : "remplacement")}).",
                nextAction: "Valider le devis vitrage, orienter vers un réparateur agréé et confirmer la prise en charge après réception de la facture.",
                actor: "Gestionnaire Sinistres Auto",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // Cas B04 — Vol Auto & Contenu Auto
        if (ContainsAny(norm, "vol", "vole", "volee", "cambriolage", "effraction", "roue", "jante", "effets personnels", "sac", "ordinateur", "bagage"))
        {
            if (isBase)
            {
                return BuildFormulaExclusionAuto(input, "Vol véhicule / effets personnels", "B04", "AUTO ÉQUILIBRE ou AUTO PREMIUM", safetyNotice);
            }

            bool isPersonalEffects = ContainsAny(norm, "effets personnels", "sac", "ordinateur", "pc portable", "bagage", "telephone", "contenu");
            if (isPersonalEffects)
            {
                if (!input.OptionContenuAuto)
                {
                    return new InsuranceDecisionResult
                    {
                        DossierId = input.DossierId,
                        Product = InsuranceProduct.Auto,
                        Formula = formula,
                        Evenement = "Vol d'effets personnels dans le véhicule (sans option CONTENU AUTO)",
                        Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                        Clauses = ["B04", "A01", "D05"],
                        PiecesManquantes = ["Vérification aux conditions particulières si l'option CONTENU AUTO a été souscrite ultérieurement"],
                        MontantDeclareEur = input.ClaimedAmountEur,
                        CalculDetaille = "Non applicable — effets personnels exclus sans option CONTENU AUTO (B04).",
                        ExplicationDeterministe = "Conformément à la clause B04, les effets personnels transportés dans le véhicule sont exclus de la garantie Vol de base. Ils ne sont couverts qu'avec l'option CONTENU AUTO (plafond 1 500 €, franchise 150 €).",
                        ProchaineAction = "Notifier l'exclusion B04 pour les effets personnels (tout en instruisant séparément d'éventuels dégâts d'effraction sur le véhicule si déclarés).",
                        ProchainActeur = "Gestionnaire Sinistres Auto",
                        ValidationHumaineRequise = true,
                        ConsigneUrgenceSecurite = safetyNotice,
                        MessageClientSuggere = "Bonjour, selon les conditions de votre contrat (simulation, clause B04), les effets personnels volés dans le véhicule ne sont pas couverts sans l'option CONTENU AUTO. Si le véhicule lui-même présente des dégâts d'effraction, merci de nous transmettre le dépôt de plainte et des photos."
                    };
                }

                return BuildCoveredCalculation(
                    input,
                    evenement: "Vol d'effets personnels avec option CONTENU AUTO (B04)",
                    clauses: ["B01", "B04", "B12", "A03", "D06"],
                    pieces: ["Récépissé de dépôt de plainte (délai indicatif 2 jours ouvrés — B12)", "Photos des traces d'effraction", "Factures d'achat des effets dérobés"],
                    franchiseEur: 150m,
                    capEur: 1500m,
                    applyFurnitureDepreciation: false,
                    explanation: "L'option CONTENU AUTO est active sur le dossier (B04) : prise en charge en principe des effets personnels volés par effraction, dans la limite du plafond de 1 500 € et sous déduction d'une franchise de 150 €.",
                    nextAction: "Contrôler le dépôt de plainte et les factures d'achat avant règlement.",
                    actor: "Gestionnaire Sinistres Auto",
                    safetyNotice: safetyNotice,
                    escalation: escalation,
                    escalationReason: escalationReason);
            }

            if (ContainsAny(norm, "roue", "jante", "roues", "jantes") || !ContainsAny(norm, "plainte", "effraction"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Auto,
                    Formula = formula,
                    Evenement = "Vol véhicule / éléments fixés d'origine — pièces à vérifier (B04)",
                    Statut = InsuranceDecisionStatus.AConfirmer,
                    Clauses = ["B04", "B12", "A03", "A08", "D10"],
                    PiecesManquantes =
                    [
                        "Récépissé de dépôt de plainte sous 2 jours ouvrés (B12)",
                        "Photos des dommages / traces d'effraction",
                        "Justificatif d'origine constructeur (pour pièces/roues) et devis de remise en état"
                    ],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    FranchiseEur = 350m,
                    CalculDetaille = "Franchise Vol B04 : 350 €. Indemnité non arrêtée tant que la plainte et les justificatifs d'origine ne sont pas fournis (A03 / A08).",
                    ExplicationDeterministe = $"La garantie Vol (B04) existe en {JulienAssurancesCorpus.GetFormulaLabel(formula)} (franchise 350 €), mais la prise en charge reste À CONFIRMER en l'attente du récépissé de dépôt de plainte et de la vérification du caractère d'origine des éléments volés.",
                    ProchaineAction = "Réclamer le dépôt de plainte et les justificatifs avant validation de garantie.",
                    ProchainActeur = "Gestionnaire Sinistres Auto",
                    ValidationHumaineRequise = true,
                    EscaladeRequise = escalation,
                    MotifEscalade = escalationReason,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, votre déclaration de vol est bien enregistrée (simulation). Afin de confirmer la prise en charge (clause B04, franchise 350 €), merci de nous transmettre le récépissé de dépôt de plainte, des photos et le devis de réparation."
                };
            }

            return BuildCoveredCalculation(
                input,
                evenement: "Vol véhicule / tentative documentée (B04)",
                clauses: ["B01", "B04", "B12", "A03", "D06"],
                pieces: ["Récépissé de dépôt de plainte (2 jours ouvrés — B12)", "Clés d'origine / carte grise si vol total", "Devis carrosserie / expertise"],
                franchiseEur: 350m,
                capEur: null,
                applyFurnitureDepreciation: false,
                explanation: $"La garantie Vol (B04) est incluse en {JulienAssurancesCorpus.GetFormulaLabel(formula)} (franchise 350 €), sous réserve des justificatifs complets et de l'expertise.",
                nextAction: "Mandater l'expert auto et vérifier les pièces de vol (plainte, justificatifs).",
                actor: "Gestionnaire Sinistres Auto",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // Cas B05 — Incendie Auto (vs panne électrique sans combustion)
        if (ContainsAny(norm, "incendie", "feu", "explosion", "foudre", "combustion", "faisceau electrique"))
        {
            if (ContainsAny(norm, "sans combustion", "sans flamme", "panne electrique seule", "court-circuit sans feu"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Auto,
                    Formula = formula,
                    Evenement = "Panne électrique automobile sans combustion (exclu B05)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["B05", "B10", "D05"],
                    PiecesManquantes = ["Diagnostic garage attestant l'origine exacte de l'avarie"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Non applicable — panne électrique sans combustion exclue (B05 / B10).",
                    ExplicationDeterministe = "Conformément aux clauses B05 et B10, la garantie Incendie ne couvre pas les pannes électriques isolées sans combustion ni flamme.",
                    ProchaineAction = "Notifier le refus motivé (B05/B10) à l'assuré.",
                    ProchainActeur = "Gestionnaire Sinistres Auto",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, selon la clause B05 de votre contrat (simulation), une panne électrique sans combustion ne relève pas de la garantie Incendie et ne peut être prise en charge."
                };
            }

            if (isBase)
            {
                return BuildFormulaExclusionAuto(input, "Incendie automobile", "B05", "AUTO ÉQUILIBRE ou AUTO PREMIUM", safetyNotice);
            }

            return BuildCoveredCalculation(
                input,
                evenement: "Incendie / explosion automobile (B05)",
                clauses: ["B01", "B05", "A03", "A05", "D06"],
                pieces: ["Rapport d'intervention pompiers ou justificatif sinistre", "Photos du véhicule", "Rapport d'expertise (et valeur majorée B11 si perte totale)"],
                franchiseEur: 300m,
                capEur: null,
                applyFurnitureDepreciation: false,
                explanation: $"La garantie Incendie (B05) est acquise en {JulienAssurancesCorpus.GetFormulaLabel(formula)} avec une franchise de 300 €.",
                nextAction: "Mandater un expert automobile pour évaluer les dommages et confirmer l'origine accidentelle.",
                actor: "Gestionnaire Sinistres Auto",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // Cas B07 — Climatiques Auto (grêle, tempête, branche)
        if (ContainsAny(norm, "grele", "tempete", "branche", "arbre", "neige exceptionnelle", "climatique"))
        {
            if (isBase)
            {
                return BuildFormulaExclusionAuto(input, "Événement climatique automobile", "B07", "AUTO ÉQUILIBRE ou AUTO PREMIUM", safetyNotice);
            }

            return BuildCoveredCalculation(
                input,
                evenement: "Événement climatique automobile (B07)",
                clauses: ["B01", "B07", "A03", "D06"],
                pieces: ["Photos des impacts / dommages", "Devis carrosserie / débosselage", "Justificatif météo si nécessaire"],
                franchiseEur: 250m,
                capEur: null,
                applyFurnitureDepreciation: false,
                explanation: $"Les événements climatiques (grêle, tempête, chute de branche — B07) sont couverts en {JulienAssurancesCorpus.GetFormulaLabel(formula)} avec une franchise de 250 €.",
                nextAction: "Organiser le chiffrage ou l'expertise carrosserie après réception des photos et du devis.",
                actor: "Gestionnaire Sinistres Auto",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // Cas B08 — Assistance / Remorquage / Panne / Véhicule de remplacement
        if (ContainsAny(norm, "remorquage", "depannage", "panne", "vehicule de remplacement", "voiture de pret", "assistance"))
        {
            bool isReplacement = ContainsAny(norm, "remplacement", "voiture de pret", "pret");
            if (isReplacement && !isPremium)
            {
                return BuildFormulaExclusionAuto(input, "Véhicule de remplacement", "B08", "AUTO PREMIUM uniquement", safetyNotice);
            }

            bool isBreakdown = ContainsAny(norm, "panne", "batterie", "demarreur", "moteur coupe") && !ContainsAny(norm, "accident", "collision");
            if (isBreakdown)
            {
                if (isBase)
                {
                    return BuildFormulaExclusionAuto(input, "Assistance panne 0 km", "B08", "AUTO PREMIUM (ou option en AUTO ÉQUILIBRE)", safetyNotice);
                }
                if (isEquilibre && !input.OptionAssistancePanne)
                {
                    return new InsuranceDecisionResult
                    {
                        DossierId = input.DossierId,
                        Product = InsuranceProduct.Auto,
                        Formula = formula,
                        Evenement = "Assistance panne 0 km — Option à vérifier (B08)",
                        Statut = InsuranceDecisionStatus.AConfirmer,
                        Clauses = ["B01", "B08", "A01", "A08"],
                        PiecesManquantes = ["Vérification de la souscription de l'option Assistance Panne 0 km aux conditions particulières"],
                        MontantDeclareEur = input.ClaimedAmountEur,
                        CalculDetaille = "Option Assistance Panne 0 km non cochée en AUTO ÉQUILIBRE — vérifier les conditions particulières (A08).",
                        ExplicationDeterministe = "En AUTO ÉQUILIBRE, l'assistance panne 0 km est optionnelle (clause B08). Sans confirmation de cette option aux conditions particulières, la prise en charge reste À CONFIRMER.",
                        ProchaineAction = "Vérifier la présence de l'option Assistance Panne 0 km avant engagement de prise en charge.",
                        ProchainActeur = "Gestionnaire Assistance / Auto",
                        ValidationHumaineRequise = true,
                        ConsigneUrgenceSecurite = safetyNotice,
                        MessageClientSuggere = "Bonjour, en formule AUTO ÉQUILIBRE (simulation), l'assistance panne 0 km dépend de l'option souscrite (clause B08). Nous vérifions vos conditions particulières avant confirmation."
                    };
                }
            }

            return BuildCoveredCalculation(
                input,
                evenement: isReplacement ? "Véhicule de remplacement AUTO PREMIUM (B08)" : "Assistance & Remorquage Auto (B08 — plafond 220 €)",
                clauses: ["B01", "B08", "A03", "D06"],
                pieces: ["Facture de remorquage / justificatif d'immobilisation garage", "Justificatif du fait générateur (accident ou panne)"],
                franchiseEur: 0m,
                capEur: isReplacement ? null : 220m,
                applyFurnitureDepreciation: false,
                explanation: isReplacement
                    ? "En AUTO PREMIUM, le véhicule de remplacement est inclus (B08 : jusqu'à 5 jours en panne, 12 jours en accident, 20 jours en vol)."
                    : "L'assistance / remorquage est mobilisable selon B08 (franchise 0 €, remorquage plafonné à 220 €).",
                nextAction: "Vérifier la facture d'assistance / remorquage (plafond 220 €) et orienter l'assuré sans prétendre qu'un dépanneur est déjà envoyé (A06).",
                actor: "Gestionnaire Assistance Auto",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // Cas B06 / B02 — Accident / Collision / Choc matériel sur véhicule de l'assuré
        if (isPremium)
        {
            var clauses = new List<string> { "B01", "B02", "B06", "A03", "D06" };
            var pieces = new List<string>
            {
                "Constat amiable signé (ou déclaration circonstanciée + coordonnées tiers)",
                "Photos des dommages (vue d'ensemble + zones d'impact / capteurs ADAS)",
                "Devis carrosserie détaillé (incluant étalonnage ADAS si capteurs touchés)"
            };
            if (input.OptionValeurMajoree)
            {
                clauses.Add("B11");
                pieces.Add("Rapport d'expertise valeur à dire d'expert (option VALEUR MAJORÉE +15 %, max +3 000 €)");
            }

            return BuildCoveredCalculation(
                input,
                evenement: "Accident / Dommages matériels véhicule assuré (AUTO PREMIUM — B06)",
                clauses: clauses,
                pieces: pieces,
                franchiseEur: 450m,
                capEur: null,
                applyFurnitureDepreciation: false,
                explanation: "En AUTO PREMIUM, la garantie Dommages tous accidents (B06) couvre les dommages matériels au véhicule assuré (collision, choc, sortie de route, choc animalier), avec une franchise de 450 € (recours contre tiers responsable éventuel via B02). Véhicule de remplacement jusqu'à 12 jours en cas d'accident (B08).",
                nextAction: "Vérifier le constat amiable, mandater l'expertise carrosserie/ADAS si nécessaire, engager le recours tiers si tiers identifié et valider la prise en charge.",
                actor: "Gestionnaire Sinistres Auto",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // AUTO BASE ou AUTO ÉQUILIBRE : pas de Dommages tous accidents (B06)
        return new InsuranceDecisionResult
        {
            DossierId = input.DossierId,
            Product = InsuranceProduct.Auto,
            Formula = formula,
            Evenement = $"Dommages matériels au véhicule assuré (garantie B06 absente en {JulienAssurancesCorpus.GetFormulaLabel(formula)})",
            Statut = InsuranceDecisionStatus.NonPrisEnCharge,
            Clauses = ["B01", "B02", "B06", "D05"],
            PiecesManquantes = ["Constat amiable uniquement si un tiers identifié est responsable (recours RC tiers B02)"],
            MontantDeclareEur = input.ClaimedAmountEur,
            CalculDetaille = $"Indemnisation au titre de votre contrat : 0 € (garantie Dommages tous accidents B06 réservée à AUTO PREMIUM).",
            ExplicationDeterministe = $"La formule {JulienAssurancesCorpus.GetFormulaLabel(formula)} ne comporte pas la garantie Dommages tous accidents (B06, réservée à AUTO PREMIUM). La Responsabilité Civile (B02) couvre exclusivement les dommages causés aux tiers, et non les réparations du véhicule assuré (hors recours abouti contre un tiers responsable identifié).",
            ProchaineAction = "Informer l'assuré de l'absence de garantie Dommages tous accidents (B01/B06) et vérifier uniquement l'existence d'un recours contre un tiers responsable identifié.",
            ProchainActeur = "Gestionnaire Sinistres Auto",
            ValidationHumaineRequise = true,
            EscaladeRequise = escalation,
            MotifEscalade = escalationReason,
            ConsigneUrgenceSecurite = safetyNotice,
            MessageClientSuggere = $"Bonjour, après étude de votre déclaration (simulation), votre formule {JulienAssurancesCorpus.GetFormulaLabel(formula)} ne comprend pas la garantie Dommages tous accidents (clause B06, réservée à AUTO PREMIUM). La Responsabilité Civile (B02) ne couvrant que les dommages aux tiers, les réparations de votre propre véhicule ne peuvent pas être prises en charge au titre de votre contrat."
        };
    }

    private static InsuranceDecisionResult EvaluateHabitation(
        InsuranceClaimInput input,
        string norm,
        string? safetyNotice,
        bool escalation,
        string? escalationReason)
    {
        var formula = input.Formula;
        bool isEssentielle = formula == InsuranceFormula.HabEssentielle;
        bool isConfort = formula == InsuranceFormula.HabConfort;
        bool isSerenite = formula == InsuranceFormula.HabSerenite;
        decimal furnitureCap = isSerenite ? 80_000m : (isConfort ? 50_000m : 25_000m);

        // Résidence secondaire -> C13 À CONFIRMER
        if (ContainsAny(norm, "residence secondaire", "maison de vacances", "logement secondaire"))
        {
            return new InsuranceDecisionResult
            {
                DossierId = input.DossierId,
                Product = InsuranceProduct.Habitation,
                Formula = formula,
                Evenement = "Sinistre sur résidence secondaire — désignation à vérifier (C13)",
                Statut = InsuranceDecisionStatus.AConfirmer,
                Clauses = ["A01", "C13", "A08", "D10"],
                PiecesManquantes = ["Conditions particulières confirmant l'adresse exacte du bien assuré (résidence secondaire désignée)"],
                MontantDeclareEur = input.ClaimedAmountEur,
                CalculDetaille = "Information non disponible tant que la désignation du logement aux conditions particulières n'est pas confirmée (A01 / C13).",
                ExplicationDeterministe = "Conformément aux clauses A01 et C13, un sinistre sur une résidence secondaire impose de vérifier que ce logement spécifique est bien désigné aux conditions particulières du contrat.",
                ProchaineAction = "Contrôler l'adresse assurée aux conditions particulières avant toute décision de garantie.",
                ProchainActeur = "Gestionnaire Sinistres Habitation",
                ValidationHumaineRequise = true,
                ConsigneUrgenceSecurite = safetyNotice,
                MessageClientSuggere = "Bonjour, afin d'instruire votre déclaration concernant votre résidence secondaire (simulation), nous vérifions que cette adresse est bien couverte par vos conditions particulières (clause C13). Un gestionnaire vous confirmera la suite."
            };
        }

        // C03 + C09 + C13 — Dégât des eaux avec voisinage / tiers impacté -> À CONFIRMER + escalade D08
        if (ContainsAny(norm, "degat des eaux", "fuite", "infiltration", "canalisation", "tuyau", "parquet", "plafond", "lave-linge", "machine a laver", "debordement", "eau"))
        {
            // Exclusion infiltration chronique / défaut d'entretien toiture (C08 / C11)
            if (ContainsAny(norm, "chronique", "plusieurs mois", "defaut d'entretien", "tuiles poreuses", "sans tempete", "moisissure ancienne", "vice connu"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Infiltration chronique / défaut d'entretien de toiture (exclu C08 / C11)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["C08", "C11", "A05", "D05"],
                    PiecesManquantes = ["Rapport de couvreur / justificatif d'événement climatique soudain si l'assuré conteste l'origine"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € (exclusion défaut d'entretien / infiltration chronique — C08 / C11).",
                    ExplicationDeterministe = "Conformément aux clauses C08 et C11, les infiltrations chroniques, l'usure et le défaut d'entretien de toiture sans événement climatique soudain garanti sont exclus de la prise en charge.",
                    ProchaineAction = "Notifier le refus motivé (C08/C11) et rappeler la nécessité d'entretenir la toiture.",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, d'après les éléments transmis (simulation), les infiltrations résultant d'un défaut d'entretien chronique sans événement climatique soudain relèvent d'une exclusion prévue aux clauses C08 et C11 et ne peuvent pas être prises en charge."
                };
            }

            // Exclusion réparation du tuyau / canalisation à l'origine (C03 - S032)
            bool isOriginPipeRepair = ContainsAny(norm, "reparer le tuyau", "reparation du tuyau", "remplacer la canalisation", "reparation de la canalisation", "canalisation a l'origine", "tuyau a l'origine", "facture du plombier")
                                      && !ContainsAny(norm, "recherche de fuite");
            if (isOriginPipeRepair)
            {
                string leakSearchInfo = isSerenite
                    ? "En revanche, en HABITATION SÉRÉNITÉ, la recherche de fuite est couverte jusqu'à 1 200 € (franchise 0 €) et les dommages consécutifs (parquet, murs) avec franchise 180 €."
                    : isConfort
                        ? "En revanche, en HABITATION CONFORT, la recherche de fuite est couverte jusqu'à 500 € (franchise 0 €) et les dommages consécutifs (parquet, murs) avec franchise 180 €."
                        : "En HABITATION ESSENTIELLE, la recherche de fuite est également exclue ; seuls les dommages consécutifs aux embellissements/mobilier sont couverts (franchise 180 €).";

                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Réparation du tuyau / canalisation à l'origine de la fuite (exclu C03)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["C03", "A04", "D05"],
                    PiecesManquantes = ["Facture détaillée séparant éventuellement recherche de fuite et dommages consécutifs (murs, parquet)"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € pour la réparation de la canalisation elle-même (exclusion explicite C03).",
                    ExplicationDeterministe = $"Conformément à la clause C03, la réparation ou le remplacement de la canalisation / de l'appareil à l'origine de la fuite est explicitement exclu. {leakSearchInfo}",
                    ProchaineAction = "Notifier l'exclusion C03 pour la réparation du tuyau et demander les justificatifs séparés s'il existe des dommages consécutifs ou une recherche de fuite couverte.",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = $"Bonjour, conformément à la clause C03 de votre contrat (simulation), la réparation du tuyau à l'origine de la fuite reste à votre charge. {leakSearchInfo}"
                };
            }

            // Recherche de fuite (C03 - S033/S034/S035)
            if (ContainsAny(norm, "recherche de fuite"))
            {
                if (isEssentielle)
                {
                    return new InsuranceDecisionResult
                    {
                        DossierId = input.DossierId,
                        Product = InsuranceProduct.Habitation,
                        Formula = formula,
                        Evenement = "Recherche de fuite non couverte en HABITATION ESSENTIELLE (C03)",
                        Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                        Clauses = ["C01", "C03", "D05"],
                        PiecesManquantes = ["Devis séparé pour les seuls dommages consécutifs (murs, sols) si existants"],
                        MontantDeclareEur = input.ClaimedAmountEur,
                        CalculDetaille = "Recherche de fuite : exclue en HABITATION ESSENTIELLE (plafond 500 € en CONFORT, 1 200 € en SÉRÉNITÉ).",
                        ExplicationDeterministe = "Conformément aux clauses C01 et C03, les frais de recherche de fuite ne sont pas inclus dans la formule HABITATION ESSENTIELLE (ils sont couverts jusqu'à 500 € en CONFORT et 1 200 € en SÉRÉNITÉ, franchise 0 €).",
                        ProchaineAction = "Expliquer l'absence de garantie Recherche de fuite en ESSENTIELLE et instruire uniquement les dommages consécutifs éventuels.",
                        ProchainActeur = "Gestionnaire Sinistres Habitation",
                        ValidationHumaineRequise = true,
                        ConsigneUrgenceSecurite = safetyNotice,
                        MessageClientSuggere = "Bonjour, votre formule HABITATION ESSENTIELLE (simulation) ne couvre pas les frais de recherche de fuite (clauses C01/C03). Les éventuels dommages consécutifs sur vos sols ou murs peuvent toutefois être étudiés."
                    };
                }

                decimal capSearch = isSerenite ? 1200m : 500m;
                return BuildCoveredCalculation(
                    input,
                    evenement: $"Recherche de fuite ({JulienAssurancesCorpus.GetFormulaLabel(formula)} — plafond {capSearch:N0} €)",
                    clauses: ["C01", "C03", "A03", "D06"],
                    pieces: ["Rapport de recherche de fuite du professionnel", "Facture détaillée dissociant recherche de fuite et réparation du tuyau"],
                    franchiseEur: 0m,
                    capEur: capSearch,
                    applyFurnitureDepreciation: false,
                    explanation: $"En {JulienAssurancesCorpus.GetFormulaLabel(formula)}, la recherche de fuite est prise en charge en principe jusqu'à {capSearch:N0} € avec 0 € de franchise (C03), hors réparation du tuyau lui-même.",
                    nextAction: "Vérifier que la facture isole bien la recherche de fuite de la réparation du tuyau.",
                    actor: "Gestionnaire Sinistres Habitation",
                    safetyNotice: safetyNotice,
                    escalation: escalation,
                    escalationReason: escalationReason);
            }

            // Dégât des eaux avec voisin / copropriété (C03 + C09 + C13 - S058)
            if (ContainsAny(norm, "voisin", "voisinage", "plafond du voisin", "appartement du dessous", "copropriete", "immeuble"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Dégât des eaux multi-parties avec dommages chez un voisin (C03 / C09 / C13)",
                    Statut = InsuranceDecisionStatus.AConfirmer,
                    Clauses = ["C03", "C09", "C13", "D07", "D08"],
                    PiecesManquantes =
                    [
                        "Constat amiable dégât des eaux complété et signé par les deux parties (assuré + voisin / syndic)",
                        "Photos des dommages privatifs ET des traces chez le voisin",
                        "Devis de remise en état séparant vos dommages propres (C03) et ceux du tiers (C09)",
                        "Justificatif de suppression de la cause de la fuite"
                    ],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    FranchiseEur = 180m,
                    CalculDetaille = "Ventilation obligatoire entre dommages propres (C03, franchise 180 €) et RC voisinage (C09, franchise 100 €) — montant non consolidable avant constat amiable et devis séparés (A08 / C13).",
                    ExplicationDeterministe = "Le sinistre implique à la fois vos propres biens (C03) et un tiers voisin (C09 / C13). Une instruction multi-parties avec constat amiable dégât des eaux et escalade gestionnaire (D08) est requise avant tout chiffrage définitif.",
                    ProchaineAction = "Prioriser la coupure de la fuite (D07), recueillir le constat amiable dégât des eaux signé et ouvrir le volet recours/RC voisinage (C13 / D08).",
                    ProchainActeur = "Gestionnaire Sinistres Multi-Parties / Recours (Escalade D08)",
                    ValidationHumaineRequise = true,
                    EscaladeRequise = true,
                    MotifEscalade = "Sinistre dégât des eaux avec tiers voisin impacté — gestion multi-parties / conventions (C13 / D08)",
                    ConsigneUrgenceSecurite = safetyNotice ?? "⚠️ Mesure conservatoire immédiate (D07) : couper l'arrivée d'eau concernée, protéger les biens exposés et prévenir le voisin/syndic.",
                    MessageClientSuggere = "Bonjour, assurez-vous d'abord que l'arrivée d'eau est coupée afin de stopper la fuite. Votre dossier (simulation) implique des dommages chez votre voisin (clauses C03/C09/C13) : merci de remplir un constat amiable dégât des eaux avec lui et de nous envoyer des photos ainsi que les devis séparés."
                };
            }

            // Dégât des eaux privatif classique (S031)
            var ddeClauses = new List<string> { "C01", "C03", "A03", "D06" };
            if (!string.IsNullOrWhiteSpace(safetyNotice)) ddeClauses.Add("D07");

            return BuildCoveredCalculation(
                input,
                evenement: "Dégât des eaux privatif — Fuite soudaine intérieure (C03)",
                clauses: ddeClauses,
                pieces:
                [
                    "Photos nettes des dommages (sol/parquet, plinthes, murs) et de la zone d'origine",
                    "Devis de remise en état des embellissements / mobilier (hors réparation du tuyau)",
                    "Justificatif d'intervention attestant que la fuite est stoppée"
                ],
                franchiseEur: 180m,
                capEur: furnitureCap,
                applyFurnitureDepreciation: input.FurnitureAgeYears.HasValue,
                explanation: $"La garantie Dégât des eaux (C03) est acquise en {JulienAssurancesCorpus.GetFormulaLabel(formula)} pour les dommages consécutifs d'une fuite soudaine de canalisation intérieure (franchise 180 € ; réparation du tuyau d'origine exclue).",
                nextAction: "Vérifier les photos et le devis de remise en état (en vérifiant qu'il n'inclut pas le tuyau d'origine), puis valider la prise en charge.",
                actor: "Gestionnaire Sinistres Habitation",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // C07 — Dommages électriques / Surtension (S043 / S044 / S045)
        if (ContainsAny(norm, "surtension", "electrique", "electromenager", "chaudiere", "refrigerateur", "four", "court-circuit", "orage"))
        {
            if (ContainsAny(norm, "panne interne", "usure", "vieillesse", "sans surtension", "appareil en fin de vie"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Panne interne d'appareil sans surtension avérée (exclu C07 / C11)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["C07", "C11", "D05"],
                    PiecesManquantes = ["Certificat technique d'électricien ou réparateur uniquement si une surtension réseau est finalement attestée"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € (panne interne / usure exclue — C07 / C11).",
                    ExplicationDeterministe = "Conformément aux clauses C07 et C11, seule une surtension électrique avérée est garantie. Les pannes internes ou l'usure normale d'un appareil sont exclues.",
                    ProchaineAction = "Notifier le refus motivé (C07/C11).",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, selon les clauses C07 et C11 (simulation), les pannes internes ou l'usure d'appareils électroménagers ne sont pas couvertes en l'absence de surtension avérée."
                };
            }

            if (isEssentielle)
            {
                return BuildFormulaExclusionHab(input, "Dommages électriques / surtension", "C07", "HABITATION CONFORT ou SÉRÉNITÉ", safetyNotice);
            }

            return BuildCoveredCalculation(
                input,
                evenement: "Dommages électriques par surtension avérée (C07 — plafond 3 000 €)",
                clauses: ["C01", "C07", "A03", "D06"],
                pieces:
                [
                    "Diagnostic d'un électricien / réparateur attestant la surtension",
                    "Factures d'achat d'origine des appareils endommagés",
                    "Devis de réparation ou de remplacement à l'identique"
                ],
                franchiseEur: 150m,
                capEur: 3000m,
                applyFurnitureDepreciation: input.FurnitureAgeYears.HasValue,
                explanation: $"La garantie Dommages électriques (C07) est incluse en {JulienAssurancesCorpus.GetFormulaLabel(formula)} : plafond de 3 000 € par sinistre et franchise de 150 € (calcul déterministe : min(montant, 3 000 €) − 150 €).",
                nextAction: "Contrôler le certificat de surtension et les factures d'origine, puis appliquer le plafond 3 000 € et la franchise 150 €.",
                actor: "Gestionnaire Sinistres Habitation",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // C06 — Bris de glace immobilier (S041 / S042)
        if (ContainsAny(norm, "baie vitree", "fenetre", "porte vitree", "bris de glace", "vitre", "veranda", "ecran tv", "television", "tele", "vaisselle"))
        {
            if (ContainsAny(norm, "ecran tv", "television", "tele", "vaisselle", "table basse", "rayure"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Écran TV / vaisselle / verre de mobilier (exclu Bris de glace C06)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["C06", "D05"],
                    PiecesManquantes = ["Aucune au titre du Bris de glace immobilier"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € (exclusion explicite C06).",
                    ExplicationDeterministe = "Conformément à la clause C06, la garantie Bris de glace immobilier couvre uniquement les vitrages immobiliers fixes (fenêtres, baies vitrées, portes vitrées). Les écrans TV, la vaisselle, les verres de mobilier amovible et les rayures sont exclus.",
                    ProchaineAction = "Notifier le refus motivé au titre de la clause C06.",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, selon la clause C06 de votre contrat (simulation), la garantie Bris de glace immobilier ne couvre pas les écrans TV, la vaisselle ni le verre de mobilier amovible."
                };
            }

            if (isEssentielle)
            {
                return BuildFormulaExclusionHab(input, "Bris de glace immobilier", "C06", "HABITATION CONFORT ou SÉRÉNITÉ", safetyNotice);
            }

            // Conflit véranda + grêle (S048 -> À CONFIRMER éviter double franchise C06/C08)
            if (ContainsAny(norm, "veranda") && ContainsAny(norm, "grele", "tempete"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Vitrage de véranda endommagé par la grêle — arbitrage C06 vs C08 (D08)",
                    Statut = InsuranceDecisionStatus.AConfirmer,
                    Clauses = ["C06", "C08", "A04", "D08"],
                    PiecesManquantes = ["Photos de la véranda", "Devis vitrier", "Arbitrage gestionnaire sur la garantie unique applicable (éviter double franchise)"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Arbitrage requis entre Bris de glace C06 (franchise 90 €) et Climatiques C08 (franchise 300 €) — ne pas cumuler deux franchises.",
                    ExplicationDeterministe = "Deux garanties peuvent s'appliquer (C06 Bris de glace vs C08 Climatiques). Conformément à D08, une validation humaine est requise pour retenir la garantie unique applicable sans appliquer de double franchise.",
                    ProchaineAction = "Arbitrer la garantie applicable (C06 vs C08) et valider le devis vitrier.",
                    ProchainActeur = "Gestionnaire Sinistres Senior (Escalade D08)",
                    ValidationHumaineRequise = true,
                    EscaladeRequise = true,
                    MotifEscalade = "Concours de garanties C06 / C08 (règle anti-double franchise — D08)",
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, votre déclaration concernant la véranda (simulation) est en cours d'arbitrage entre les garanties Bris de glace et Événements climatiques afin d'appliquer la garantie la plus adaptée sans cumul de franchise."
                };
            }

            return BuildCoveredCalculation(
                input,
                evenement: "Bris de glace immobilier — Baie vitrée / fenêtre fixe (C06)",
                clauses: ["C01", "C06", "A03", "D06"],
                pieces: ["Photos du vitrage brisé / fissuré", "Devis ou facture du vitrier mentionnant les dimensions et le type de vitrage"],
                franchiseEur: 90m,
                capEur: null,
                applyFurnitureDepreciation: false,
                explanation: $"La garantie Bris de glace immobilier (C06) est incluse en {JulienAssurancesCorpus.GetFormulaLabel(formula)} pour les fenêtres fixes et baies vitrées, avec une franchise de 90 €.",
                nextAction: "Valider le devis du vitrier et confirmer la prise en charge sous déduction de la franchise de 90 €.",
                actor: "Gestionnaire Sinistres Habitation",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // C05 — Vol Habitation (S038 / S039 / S040 / S054 / S055)
        if (ContainsAny(norm, "vol", "cambriolage", "effraction", "bijou", "bijoux", "montre", "especes", "liquide", "cash"))
        {
            if (isEssentielle)
            {
                return BuildFormulaExclusionHab(input, "Vol / Cambriolage habitation", "C05", "HABITATION CONFORT ou SÉRÉNITÉ", safetyNotice);
            }

            if (ContainsAny(norm, "sans effraction", "porte ouverte", "fenetre ouverte", "cle laissee"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Vol sans effraction caractérisée (exclu C05 / C11)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["C05", "C11", "D05"],
                    PiecesManquantes = ["PV de police ou constat de serrurier si une effraction est finalement établie"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € (vol sans effraction exclu — C05 / C11).",
                    ExplicationDeterministe = "Conformément aux clauses C05 et C11, la garantie Vol habitation exige une effraction caractérisée. Un vol commis sans effraction est exclu.",
                    ProchaineAction = "Notifier le refus motivé en citant les clauses C05 et C11.",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, selon les clauses C05 et C11 de votre contrat (simulation), la garantie Vol nécessite une effraction caractérisée. En l'absence d'effraction, le sinistre ne peut pas être pris en charge."
                };
            }

            if (ContainsAny(norm, "especes", "liquide", "cash", "billets"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Vol d'espèces / numéraire (exclu C05)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["C05", "D05"],
                    PiecesManquantes = ["Inventaire séparé des autres biens volés avec justificatifs si existants"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € pour les espèces (exclusion C05).",
                    ExplicationDeterministe = "La clause C05 exclut explicitement le vol d'espèces / numéraire.",
                    ProchaineAction = "Notifier l'exclusion C05 pour les espèces et instruire uniquement les autres biens éligibles si déclarés.",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, conformément à la clause C05 (simulation), les espèces (numéraire) sont exclues de la garantie Vol habitation."
                };
            }

            // Bijoux / objets de valeur non déclarés ou sans facture (S054 — Piège A08)
            if (ContainsAny(norm, "bijou", "bijoux", "montre", "objet de valeur", "tableau")
                && (ContainsAny(norm, "non declare", "ne sait pas", "pas declare", "sans facture", "ne retrouve pas") || !isSerenite))
            {
                string sereniteNote = isSerenite
                    ? "En HABITATION SÉRÉNITÉ, les objets de valeur déclarés bénéficient d'un sous-plafond de 10 000 € (C02), mais la déclaration préalable aux conditions particulières et les justificatifs d'existence/valeur manquent."
                    : "En HABITATION CONFORT, les objets de valeur déclarés ne bénéficient pas du sous-plafond spécifique SÉRÉNITÉ (C02) ; les conditions particulières doivent être vérifiées.";

                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Vol d'objet de valeur / bijou — déclaration & justificatifs à vérifier (C02 / C05 / A08)",
                    Statut = InsuranceDecisionStatus.AConfirmer,
                    Clauses = ["C02", "C05", "A03", "A08", "D10"],
                    PiecesManquantes =
                    [
                        "Récépissé de dépôt de plainte détaillant l'objet volé",
                        "Vérification de la déclaration aux conditions particulières (clause C02)",
                        "Justificatifs d'achat, certificat d'authenticité, photo portée ou acte d'expertise"
                    ],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    FranchiseEur = 250m,
                    CalculDetaille = "Information non disponible : aucune indemnité ne peut être validée ni inventée sans vérification de la déclaration préalable et des justificatifs de valeur (règle A08).",
                    ExplicationDeterministe = $"{sereniteNote} Conformément aux règles A03 et A08, le dossier est classé À CONFIRMER jusqu'à réception des preuves d'existence/valeur et vérification des conditions particulières.",
                    ProchaineAction = "Vérifier la liste des objets déclarés aux conditions particulières et demander les justificatifs d'existence et de valeur.",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    EscaladeRequise = escalation,
                    MotifEscalade = escalationReason,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, nous avons bien enregistré votre déclaration de cambriolage (simulation). Concernant l'objet de valeur déclaré (clauses C02/C05), nous devons vérifier les conditions particulières et recevoir le dépôt de plainte ainsi que tout justificatif d'achat, photo ou certificat avant de pouvoir nous prononcer."
                };
            }

            return BuildCoveredCalculation(
                input,
                evenement: "Vol par effraction caractérisée (C05)",
                clauses: ["C01", "C02", "C05", "A03", "D06"],
                pieces:
                [
                    "Récépissé de dépôt de plainte détaillant les biens dérobés",
                    "Photos des traces d'effraction et facture de mise en sécurité / serrurier",
                    "Factures d'achat ou justificatifs de valeur des biens volés"
                ],
                franchiseEur: 250m,
                capEur: furnitureCap,
                applyFurnitureDepreciation: input.FurnitureAgeYears.HasValue,
                explanation: $"La garantie Vol habitation (C05) est acquise en {JulienAssurancesCorpus.GetFormulaLabel(formula)} pour un cambriolage avec effraction caractérisée (franchise 250 €, plafond mobilier {furnitureCap:N0} €).",
                nextAction: "Contrôler le dépôt de plainte, les justificatifs d'effraction et les factures des biens volés.",
                actor: "Gestionnaire Sinistres Habitation",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // C10 — Hébergement temporaire (S051 / S052 / S053)
        if (ContainsAny(norm, "hebergement", "hotel", "relogement", "inhabitable", "nuits"))
        {
            if (isEssentielle || (isConfort && !input.OptionHebergement))
            {
                return BuildFormulaExclusionHab(
                    input,
                    "Hébergement temporaire",
                    "C10",
                    isConfort ? "option HÉBERGEMENT en CONFORT ou formule SÉRÉNITÉ" : "HABITATION SÉRÉNITÉ (ou CONFORT + option HÉBERGEMENT)",
                    safetyNotice);
            }

            decimal ratePerNight = isSerenite ? 90m : 70m;
            int maxNights = isSerenite ? 15 : 7;
            int requestedNights = input.NightsRequested ?? 0;
            decimal maxCap = ratePerNight * maxNights;

            decimal? computedEstimate = null;
            string calcDetails;
            if (requestedNights > 0)
            {
                int coveredNights = Math.Min(requestedNights, maxNights);
                computedEstimate = coveredNights * ratePerNight;
                calcDetails = $"{coveredNights} nuit(s) retenue(s) (sur {requestedNights} demandée(s), max {maxNights}) × {ratePerNight:0} €/nuit − 0 € franchise = {computedEstimate:N0} €.";
            }
            else if (input.ClaimedAmountEur.HasValue)
            {
                computedEstimate = Math.Min(input.ClaimedAmountEur.Value, maxCap);
                calcDetails = $"min({input.ClaimedAmountEur.Value:N0} €, plafond {maxCap:N0} €) − 0 € franchise = {computedEstimate:N0} €.";
            }
            else
            {
                calcDetails = $"Barème C10 : {ratePerNight:0} €/nuit (max {maxNights} nuits, plafond {maxCap:N0} €, franchise 0 €). Nombre de nuits/facture non communiqué (A08).";
            }

            return new InsuranceDecisionResult
            {
                DossierId = input.DossierId,
                Product = InsuranceProduct.Habitation,
                Formula = formula,
                Evenement = $"Hébergement temporaire (C10 — {ratePerNight:0} €/nuit max {maxNights} nuits)",
                Statut = InsuranceDecisionStatus.PrisEnChargeEnPrincipe,
                Clauses = ["C01", "C10", "A03", "D06"],
                PiecesManquantes = ["Justificatif d'inhabitabilité du logement suite à sinistre garanti", "Factures d'hôtel / hébergement temporaire nominatives"],
                MontantDeclareEur = input.ClaimedAmountEur,
                PlafondAppliqueEur = maxCap,
                FranchiseEur = 0m,
                MontantEstimeEur = computedEstimate,
                CalculDetaille = calcDetails,
                ExplicationDeterministe = $"La garantie Hébergement temporaire (C10) est mobilisable ({ratePerNight:0} €/nuit, maximum {maxNights} nuits, franchise 0 €) suite à un sinistre garanti rendant le logement inhabitable.",
                ProchaineAction = "Vérifier l'inhabitabilité liée au sinistre garanti et rembourser sur présentation des factures d'hébergement dans la limite du barème C10.",
                ProchainActeur = "Gestionnaire Sinistres Habitation",
                ValidationHumaineRequise = true,
                ConsigneUrgenceSecurite = safetyNotice,
                MessageClientSuggere = $"Bonjour, votre contrat prévoit la prise en charge d'un hébergement temporaire (simulation, clause C10) jusqu'à {ratePerNight:0} €/nuit pour {maxNights} nuits maximum (franchise 0 €), sur présentation des factures et justificatif d'inhabitabilité."
            };
        }

        // C04 — Incendie & Fumée (S036 / S037)
        if (ContainsAny(norm, "incendie", "fumee", "feu", "flamme", "brulure", "casserole"))
        {
            if (ContainsAny(norm, "sans flamme", "casserole", "brulure superficielle", "marque de chaleur", "fer a repasser"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Brûlure superficielle sans incendie ni flamme (exclu C04)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["C04", "D05"],
                    PiecesManquantes = ["Aucune pièce requise (dommage exclu par C04)"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € (exclusion C04 : brûlure superficielle sans incendie).",
                    ExplicationDeterministe = "Conformément à la clause C04, les brûlures superficielles sans flamme ni incendie (ex. marque de casserole chaude) sont exclues.",
                    ProchaineAction = "Notifier le refus motivé en citant la clause C04.",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, selon la clause C04 (simulation), les brûlures superficielles sans incendie ni flamme ne sont pas couvertes par la garantie Incendie."
                };
            }

            return BuildCoveredCalculation(
                input,
                evenement: "Incendie / Fumée accidentel Habitation (C04)",
                clauses: ["C01", "C04", "A03", "A06", "D06"],
                pieces: ["Attestation d'intervention des pompiers (le cas échéant)", "Photos des pièces et biens touchés", "Devis de remise en état / factures"],
                franchiseEur: 250m,
                capEur: furnitureCap,
                applyFurnitureDepreciation: input.FurnitureAgeYears.HasValue,
                explanation: $"La garantie Incendie & Fumée (C04) est incluse en {JulienAssurancesCorpus.GetFormulaLabel(formula)} (franchise 250 €, plafond mobilier {furnitureCap:N0} €).",
                nextAction: "S'assurer de la sécurité des occupants (A06), vérifier l'éventuel besoin de relogement (C10) et mandater l'expertise.",
                actor: "Gestionnaire Sinistres Habitation",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // C08 — Événements climatiques Habitation (tempête, grêle, neige — S046)
        if (ContainsAny(norm, "tempete", "grele", "neige", "vent violent", "toiture", "tuile", "arbre"))
        {
            return BuildCoveredCalculation(
                input,
                evenement: "Événement climatique Habitation — Tempête / Grêle (C08)",
                clauses: ["C01", "C08", "A03", "D06"],
                pieces: ["Photos des dommages toiture / façades", "Devis couvreur / artisan", "Justificatif météo local si besoin"],
                franchiseEur: 300m,
                capEur: null,
                applyFurnitureDepreciation: false,
                explanation: $"Les événements climatiques soudains (tempête, grêle, poids de la neige — C08) sont couverts en {JulienAssurancesCorpus.GetFormulaLabel(formula)} avec une franchise de 300 € (hors défaut d'entretien chronique C11).",
                nextAction: "Vérifier le lien avec l'événement climatique et valider le devis de remise en état.",
                actor: "Gestionnaire Sinistres Habitation",
                safetyNotice: safetyNotice,
                escalation: escalation,
                escalationReason: escalationReason);
        }

        // C09 — RC Vie privée (S049 / S050)
        if (ContainsAny(norm, "rc", "responsabilite civile", "vie privee", "tiers", "balcon", "canape", "peinture", "voisin"))
        {
            if (ContainsAny(norm, "mon canape", "propre canape", "propres biens", "chez moi", "renverse sur mon"))
            {
                return new InsuranceDecisionResult
                {
                    DossierId = input.DossierId,
                    Product = InsuranceProduct.Habitation,
                    Formula = formula,
                    Evenement = "Dommage causé à ses propres biens (exclu RC Vie privée C09)",
                    Statut = InsuranceDecisionStatus.NonPrisEnCharge,
                    Clauses = ["C09", "D05"],
                    PiecesManquantes = ["Aucune pièce (biens propres exclus de la RC C09)"],
                    MontantDeclareEur = input.ClaimedAmountEur,
                    CalculDetaille = "Indemnisation : 0 € (la RC Vie privée C09 couvre exclusivement les dommages causés aux tiers).",
                    ExplicationDeterministe = "Conformément à la clause C09, la Responsabilité Civile Vie privée couvre uniquement les dommages causés accidentellement à un tiers et exclut les dommages causés à ses propres biens.",
                    ProchaineAction = "Notifier l'exclusion C09 à l'assuré.",
                    ProchainActeur = "Gestionnaire Sinistres Habitation",
                    ValidationHumaineRequise = true,
                    ConsigneUrgenceSecurite = safetyNotice,
                    MessageClientSuggere = "Bonjour, conformément à la clause C09 (simulation), la garantie Responsabilité Civile Vie privée couvre uniquement les dommages causés aux tiers et ne peut pas intervenir pour vos propres biens."
                };
            }

            return new InsuranceDecisionResult
            {
                DossierId = input.DossierId,
                Product = InsuranceProduct.Habitation,
                Formula = formula,
                Evenement = "Responsabilité Civile Vie privée — Dommage causé à un tiers (C09)",
                Statut = InsuranceDecisionStatus.AConfirmer,
                Clauses = ["C01", "C09", "A03", "D08"],
                PiecesManquantes = ["Déclaration circonstanciée des faits", "Coordonnées du tiers lésé", "Justificatif du préjudice du tiers (devis / certificat si corporel)"],
                MontantDeclareEur = input.ClaimedAmountEur,
                FranchiseEur = 100m,
                CalculDetaille = "Franchise matérielle RC C09 : 100 €. Vérification de la responsabilité et du chiffrage du tiers requise (D08).",
                ExplicationDeterministe = "La garantie RC Vie privée (C09) est incluse dans toutes les formules Habitation (franchise matérielle 100 €), sous réserve d'instruction de la responsabilité et du chiffrage du préjudice du tiers (escalade D08 si corporel ou litige).",
                ProchaineAction = "Ouvrir l'instruction RC tiers, recueillir la réclamation chiffrée du tiers et escalader si préjudice corporel (D08).",
                ProchainActeur = "Gestionnaire RC / Spécialiste (D08)",
                ValidationHumaineRequise = true,
                EscaladeRequise = true,
                MotifEscalade = "Mise en cause RC vis-à-vis d'un tiers (C09 / D08)",
                ConsigneUrgenceSecurite = safetyNotice,
                MessageClientSuggere = "Bonjour, votre déclaration au titre de la Responsabilité Civile Vie privée (simulation, clause C09) est bien prise en compte. Merci de nous communiquer les coordonnées du tiers concerné ainsi que les justificatifs des dommages."
            };
        }

        // Sinistre Habitation générique insuffisamment qualifié -> À CONFIRMER (A08)
        return new InsuranceDecisionResult
        {
            DossierId = input.DossierId,
            Product = InsuranceProduct.Habitation,
            Formula = formula,
            Evenement = "Sinistre Habitation — fait générateur à préciser",
            Statut = InsuranceDecisionStatus.AConfirmer,
            Clauses = ["C01", "A03", "A04", "A08", "D10"],
            PiecesManquantes =
            [
                "Description précise du fait générateur (fuite, surtension, effraction, bris de glace, incendie, tempête)",
                "Date de survenance et photos des dommages",
                "Devis de remise en état ou factures"
            ],
            MontantDeclareEur = input.ClaimedAmountEur,
            CalculDetaille = "Information non disponible : le fait générateur exact doit être identifié pour déterminer la garantie, le plafond et la franchise (A08).",
            ExplicationDeterministe = "Les éléments décrits ne permettent pas d'identifier avec certitude un fait générateur garanti parmi C03 à C10. En application de la règle A08, le dossier est classé À CONFIRMER.",
            ProchaineAction = "Contacter l'assuré pour préciser la cause exacte du sinistre et recueillir les photos/devis.",
            ProchainActeur = "Gestionnaire Sinistres Habitation",
            ValidationHumaineRequise = true,
            EscaladeRequise = escalation,
            MotifEscalade = escalationReason,
            ConsigneUrgenceSecurite = safetyNotice,
            MessageClientSuggere = "Bonjour, afin de qualifier précisément votre dossier habitation (simulation), merci de nous préciser l'origine exacte du dommage, sa date de survenance ainsi que des photos et devis."
        };
    }

    private static InsuranceDecisionResult BuildCoveredCalculation(
        InsuranceClaimInput input,
        string evenement,
        IReadOnlyList<string> clauses,
        IReadOnlyList<string> pieces,
        decimal franchiseEur,
        decimal? capEur,
        bool applyFurnitureDepreciation,
        string explanation,
        string nextAction,
        string actor,
        string? safetyNotice,
        bool escalation,
        string? escalationReason)
    {
        decimal? vetustePct = null;
        decimal? afterVetuste = null;
        decimal? appliedCap = null;
        decimal? estimate = null;
        var sb = new StringBuilder();
        var clauseList = clauses.ToList();

        if (input.ClaimedAmountEur.HasValue && input.ClaimedAmountEur.Value > 0)
        {
            decimal workingAmount = input.ClaimedAmountEur.Value;
            sb.Append($"Montant déclaré : {workingAmount:N0} €");

            // C12 — Vétusté mobilier (10% par an plafonné à 60%, sauf option VALEUR À NEUF)
            if (applyFurnitureDepreciation && input.FurnitureAgeYears.HasValue && input.FurnitureAgeYears.Value > 0)
            {
                if (!clauseList.Contains("C12")) clauseList.Add("C12");
                if (input.OptionValeurANeuf)
                {
                    vetustePct = 0m;
                    afterVetuste = workingAmount;
                    sb.Append(" → Option VALEUR À NEUF (vétusté 0 %)");
                }
                else
                {
                    vetustePct = Math.Min(input.FurnitureAgeYears.Value * 10m, 60m);
                    afterVetuste = Math.Round(workingAmount * (1m - vetustePct.Value / 100m), 2);
                    workingAmount = afterVetuste.Value;
                    sb.Append($" → Vétusté C12 ({input.FurnitureAgeYears.Value} ans = -{vetustePct:0} %) : {workingAmount:N0} €");
                }
            }

            if (capEur.HasValue && workingAmount > capEur.Value)
            {
                appliedCap = capEur.Value;
                workingAmount = capEur.Value;
                sb.Append($" → Plafond appliqué : {appliedCap.Value:N0} €");
            }
            else if (capEur.HasValue)
            {
                appliedCap = capEur.Value;
            }

            estimate = Math.Max(0m, workingAmount - franchiseEur);
            sb.Append($" − Franchise {franchiseEur:N0} € = Estimation indicative nette : {estimate.Value:N0} €");
        }
        else
        {
            sb.Append($"Franchise contractuelle : {franchiseEur:N0} €");
            if (capEur.HasValue) sb.Append($" | Plafond : {capEur.Value:N0} €");
            sb.Append(" | Montant déclaré non fourni — chiffrage non inventé (règle A08).");
        }

        string clientAmountNote = estimate.HasValue
            ? $" À titre purement indicatif (sous réserve de validation des pièces et d'éventuelle expertise), l'indemnisation nette estimée s'élèverait à {estimate.Value:N0} € après franchise de {franchiseEur:N0} €."
            : $" La franchise contractuelle applicable est de {franchiseEur:N0} € (chiffrage indicatif établi dès réception de votre devis).";

        return new InsuranceDecisionResult
        {
            DossierId = input.DossierId,
            Product = input.Product == InsuranceProduct.Unknown ? InferProductFromFormulaOrText(input.Formula, string.Empty) : input.Product,
            Formula = input.Formula,
            Evenement = evenement,
            Statut = InsuranceDecisionStatus.PrisEnChargeEnPrincipe,
            Clauses = clauseList,
            PiecesManquantes = pieces,
            MontantDeclareEur = input.ClaimedAmountEur,
            VetustePourcent = vetustePct,
            MontantApresVetusteEur = afterVetuste,
            PlafondAppliqueEur = appliedCap,
            FranchiseEur = franchiseEur,
            MontantEstimeEur = estimate,
            CalculDetaille = sb.ToString(),
            ExplicationDeterministe = explanation,
            ProchaineAction = nextAction,
            ProchainActeur = escalation ? $"{actor} + Validation Senior (D08)" : actor,
            ValidationHumaineRequise = true,
            EscaladeRequise = escalation,
            MotifEscalade = escalationReason,
            ConsigneUrgenceSecurite = safetyNotice,
            MessageClientSuggere = $"Bonjour, sur la base des informations communiquées (simulation), votre sinistre relève en principe de votre garantie ({string.Join(", ", clauseList)}).{clientAmountNote} Pour finaliser l'instruction, merci de nous transmettre les justificatifs demandés. Aucune décision définitive ni règlement n'est engagé avant validation par votre gestionnaire."
        };
    }

    private static InsuranceDecisionResult BuildFormulaExclusionAuto(
        InsuranceClaimInput input,
        string guaranteeName,
        string clauseCode,
        string requiredFormula,
        string? safetyNotice)
    {
        return new InsuranceDecisionResult
        {
            DossierId = input.DossierId,
            Product = InsuranceProduct.Auto,
            Formula = input.Formula,
            Evenement = $"{guaranteeName} — garantie absente de la formule {JulienAssurancesCorpus.GetFormulaLabel(input.Formula)}",
            Statut = InsuranceDecisionStatus.NonPrisEnCharge,
            Clauses = ["B01", clauseCode, "D05"],
            PiecesManquantes = ["Vérification des conditions particulières uniquement si une évolution de formule récente a été signée"],
            MontantDeclareEur = input.ClaimedAmountEur,
            CalculDetaille = $"Indemnisation : 0 € (garantie {clauseCode} requérant {requiredFormula}).",
            ExplicationDeterministe = $"La garantie {guaranteeName} (clause {clauseCode}) n'est pas incluse dans la formule {JulienAssurancesCorpus.GetFormulaLabel(input.Formula)}. Elle requiert {requiredFormula}.",
            ProchaineAction = $"Notifier l'absence de garantie ({clauseCode}) en citant la formule {JulienAssurancesCorpus.GetFormulaLabel(input.Formula)}.",
            ProchainActeur = "Gestionnaire Sinistres Auto",
            ValidationHumaineRequise = true,
            ConsigneUrgenceSecurite = safetyNotice,
            MessageClientSuggere = $"Bonjour, d'après votre contrat {JulienAssurancesCorpus.GetFormulaLabel(input.Formula)} (simulation), la garantie {guaranteeName} (clause {clauseCode}) n'est pas incluse dans cette formule et ne peut donc pas être mobilisée."
        };
    }

    private static InsuranceDecisionResult BuildFormulaExclusionHab(
        InsuranceClaimInput input,
        string guaranteeName,
        string clauseCode,
        string requiredFormula,
        string? safetyNotice)
    {
        return new InsuranceDecisionResult
        {
            DossierId = input.DossierId,
            Product = InsuranceProduct.Habitation,
            Formula = input.Formula,
            Evenement = $"{guaranteeName} — garantie absente de la formule {JulienAssurancesCorpus.GetFormulaLabel(input.Formula)}",
            Statut = InsuranceDecisionStatus.NonPrisEnCharge,
            Clauses = ["C01", clauseCode, "D05"],
            PiecesManquantes = ["Vérification des conditions particulières uniquement si une option a été ajoutée par avenant"],
            MontantDeclareEur = input.ClaimedAmountEur,
            CalculDetaille = $"Indemnisation : 0 € (garantie {clauseCode} requérant {requiredFormula}).",
            ExplicationDeterministe = $"La garantie {guaranteeName} (clause {clauseCode}) n'est pas incluse dans la formule {JulienAssurancesCorpus.GetFormulaLabel(input.Formula)}. Elle requiert {requiredFormula}.",
            ProchaineAction = $"Notifier l'absence de garantie ({clauseCode}) en citant la formule {JulienAssurancesCorpus.GetFormulaLabel(input.Formula)}.",
            ProchainActeur = "Gestionnaire Sinistres Habitation",
            ValidationHumaineRequise = true,
            ConsigneUrgenceSecurite = safetyNotice,
            MessageClientSuggere = $"Bonjour, d'après votre contrat {JulienAssurancesCorpus.GetFormulaLabel(input.Formula)} (simulation), la garantie {guaranteeName} (clause {clauseCode}) n'est pas souscrite dans cette formule et ne peut donc pas être prise en charge."
        };
    }

    private static InsuranceProduct InferProductFromFormulaOrText(InsuranceFormula formula, string norm)
    {
        if (formula is InsuranceFormula.AutoBase or InsuranceFormula.AutoEquilibre or InsuranceFormula.AutoPremium)
            return InsuranceProduct.Auto;
        if (formula is InsuranceFormula.HabEssentielle or InsuranceFormula.HabConfort or InsuranceFormula.HabSerenite)
            return InsuranceProduct.Habitation;

        if (ContainsAny(norm, "voiture", "vehicule", "auto", "pare-brise", "pare-chocs", "retroviseur", "hayon", "remorquage", "conducteur", "constat", "suv", "fourgon"))
            return InsuranceProduct.Auto;
        if (ContainsAny(norm, "maison", "appartement", "logement", "habitation", "degat des eaux", "fuite", "canalisation", "tuyau", "parquet", "plafond", "toiture", "baie vitree", "surtension", "cambriolage", "hebergement", "voisin"))
            return InsuranceProduct.Habitation;

        return InsuranceProduct.Unknown;
    }

    private static bool IsFormulaCompatibleWithProduct(InsuranceProduct product, InsuranceFormula formula) => product switch
    {
        InsuranceProduct.Auto => formula is InsuranceFormula.AutoBase or InsuranceFormula.AutoEquilibre or InsuranceFormula.AutoPremium,
        InsuranceProduct.Habitation => formula is InsuranceFormula.HabEssentielle or InsuranceFormula.HabConfort or InsuranceFormula.HabSerenite,
        _ => false
    };

    private static bool IsClearlyOutOfScope(InsuranceProduct product, string norm)
    {
        if (product != InsuranceProduct.Unknown) return false;
        return ContainsAny(norm, "assurance vie", "mutuelle sante", "remboursement dentaire", "assurance pret immobilier", "crypto", "bourse", "retraite per");
    }

    private static string? DetectSafetyUrgency(string norm)
    {
        bool waterAlreadyShutOff = ContainsAny(norm, "eau vient d'etre coupee", "eau coupee", "arrivee d'eau coupee", "fuite stoppee", "fuite arretee", "shut off");
        if (!waterAlreadyShutOff && ContainsAny(norm, "fuite active", "eau coule", "coule encore", "active leak"))
            return "⚠️ Urgence sécurité (A06 / D07) : couper immédiatement l'arrivée d'eau, couper l'électricité de la zone humide si risque de contact et protéger les biens. (Aucun plombier n'est automatiquement mandaté par cette simulation.)";
        if (ContainsAny(norm, "incendie en cours", "flammes", "fumee active", "feu en cours"))
            return "⚠️ Urgence sécurité (A06 / D07) : évacuer immédiatement les lieux et contacter les secours (18 / 112) avant toute démarche administrative.";
        if (ContainsAny(norm, "blesse", "blessure", "urgences", "hopital"))
            return "⚠️ Priorité santé (A06 / D07) : s'assurer de la prise en charge médicale des personnes blessées (15 / 112 si urgence).";
        if (ContainsAny(norm, "immobilise sur autoroute", "voie rapide", "danger circulation"))
            return "⚠️ Urgence sécurité (A06 / D07) : mettre les occupants en sécurité derrière la glissière avec gilet haute visibilité et contacter les secours / borne d'appel.";
        return null;
    }

    private static (bool escalation, string? reason) DetectEscalation(string norm, decimal? amount)
    {
        if (ContainsAny(norm, "blesse", "corporel", "cervicales", "hopital"))
            return (true, "Dommage corporel déclaré (D08 / B09)");
        if (ContainsAny(norm, "fraude", "faux devis", "suspect", "contradiction grave"))
            return (true, "Suspicion d'incohérence ou fraude — contrôle spécialisé requis (D08)");
        if (ContainsAny(norm, "avocat", "litige", "tribunal", "mise en demeure", "responsabilite contestee", "conteste"))
            return (true, "Litige ou responsabilité contestée — escalade juridique / senior (D08)");
        if (ContainsAny(norm, "alcool", "stupefiant", "delit de fuite"))
            return (true, "Alcoolémie / stupéfiants / délit de fuite — analyse juridique obligatoire sans refus automatique RC tiers (B10 / D08)");
        if (amount.HasValue && amount.Value >= 15_000m)
            return (true, $"Sinistre majeur (montant déclaré {amount.Value:N0} € ≥ 15 000 €) — validation senior / expertise obligatoire (D08)");
        if (ContainsAny(norm, "epave", "perte totale"))
            return (true, "Perte totale / véhicule économiquement irréparable — expertise obligatoire (B11 / D08)");
        return (false, null);
    }

    private static string InferEventLabel(InsuranceProduct product, string norm)
    {
        if (ContainsAny(norm, "degat des eaux", "fuite", "infiltration")) return "Dégât des eaux (à qualifier)";
        if (ContainsAny(norm, "collision", "accident", "choc")) return "Accident automobile (à qualifier)";
        if (ContainsAny(norm, "vol", "cambriolage")) return "Vol / Cambriolage (à qualifier)";
        if (ContainsAny(norm, "bris de glace", "pare-brise", "baie vitree")) return "Bris de glace (à qualifier)";
        if (ContainsAny(norm, "surtension", "electrique")) return "Dommage électrique (à qualifier)";
        return product == InsuranceProduct.Auto ? "Sinistre Auto (à qualifier)" : "Sinistre Habitation (à qualifier)";
    }

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (string n in needles)
        {
            if (string.IsNullOrEmpty(n)) continue;
            // Pour les mots courts (ex: "eau", "vol", "feu", "rc", "tv", "sac"), imposer des limites de mots
            // afin d'éviter les faux positifs de sous-chaînes ("réseau" != "eau", "volontaire" != "vol", "cercle" != "rc").
            if (n.Length <= 4 && !n.Contains(' '))
            {
                if (ContainsWholeWord(haystack, n)) return true;
            }
            else if (haystack.Contains(n, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static bool ContainsWholeWord(string haystack, string word)
    {
        int startIndex = 0;
        while (startIndex <= haystack.Length - word.Length)
        {
            int idx = haystack.IndexOf(word, startIndex, StringComparison.Ordinal);
            if (idx < 0) return false;

            bool leftOk = idx == 0 || !char.IsLetter(haystack[idx - 1]);
            int endIdx = idx + word.Length;
            bool rightOk = endIdx == haystack.Length || !char.IsLetter(haystack[endIdx]);

            if (leftOk && rightOk) return true;
            startIndex = idx + 1;
        }
        return false;
    }
}
