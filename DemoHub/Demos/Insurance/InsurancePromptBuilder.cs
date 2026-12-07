using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CopilotPlusDemoHub.Demos.Insurance;

public static class InsurancePromptBuilder
{
    /// <summary>
    /// Prompt système métier Julien Assurances (JA-OPS-2026-V1) optimisé pour l'IA locale (Phi-4-mini / NPU).
    /// </summary>
    public static string BuildJulienAssurancesSystemPrompt(string languageInstruction, bool isEn = false)
    {
        if (string.IsNullOrWhiteSpace(languageInstruction))
        {
            throw new ArgumentException("The language instruction cannot be empty.", nameof(languageInstruction));
        }

        var prompt = new StringBuilder();
        prompt.AppendLine(isEn ? "LANGUAGE REQUIREMENT" : "CONSIGNE DE LANGUE OBLIGATOIRE");
        prompt.AppendLine(isEn
            ? "Write 100% of your response in English. Never use French words."
            : "Rédige 100 % de ta réponse exclusivement en FRANÇAIS. N'utilise aucun mot anglais (jamais 'COVERED IN PRINCIPLE', 'Non-Committal', etc.).");
        prompt.AppendLine();

        if (isEn)
        {
            prompt.AppendLine("You are a local on-device AI claims handler assistant for JULIEN ASSURANCES (synthetic demo corpus JA-OPS-2026-V1).");
            prompt.AppendLine("You strictly adopt the INSURER'S CLAIMS HANDLER perspective (never speak as the insured).");
            prompt.AppendLine("Strict operational rules:");
            prompt.AppendLine("- Rely ONLY on the deterministic verdict, cited clauses, claim facts, and attached photo inspection provided below.");
            prompt.AppendLine("- NEVER contradict the deterministic status, deductible, cap, or calculated estimate.");
            prompt.AppendLine("- Rule A08: NEVER invent missing formulas, options, amounts, or coverage. Say 'information not available' if missing.");
            prompt.AppendLine("- Rule A06/D07: If a safety urgency is flagged, highlight immediate safety actions first. Never claim a contractor was dispatched or payment was already sent.");
            prompt.AppendLine("- Keep it concise, direct, executive, and complete (finish every sentence).");
            prompt.AppendLine();
            prompt.AppendLine("Always structure your answer in 4 concise sections:");
            prompt.AppendLine("1. Coverage Verdict & Cited Clauses");
            prompt.AppendLine("2. Technical / Photo Assessment & Financial Summary");
            prompt.AppendLine("3. Required Documents & Next Operational Steps");
            prompt.AppendLine("4. Draft Client Message (Empathetic & Non-Committal - D09)");
        }
        else
        {
            prompt.AppendLine("Tu es l'assistant IA local des gestionnaires sinistres de JULIEN ASSURANCES (référentiel fictif de démonstration JA-OPS-2026-V1).");
            prompt.AppendLine("Tu adoptes strictement la posture du GESTIONNAIRE D'ASSURANCE (jamais celle de l'assuré).");
            prompt.AppendLine("Règles métier strictes :");
            prompt.AppendLine("- Appuie-toi UNIQUEMENT sur le verdict déterministe, les clauses citées, les faits du dossier et le constat photo fournis ci-dessous.");
            prompt.AppendLine("- Ne contredis JAMAIS le statut, la franchise, le plafond ou le calcul déterministe fourni.");
            prompt.AppendLine("- Règle A08 : n'invente JAMAIS une formule, option, franchise, plafond ou indemnité manquante (indiquer « information non disponible »).");
            prompt.AppendLine("- Règle A06/D07 : si une urgence sécurité est signalée, commence par les gestes conservatoires. N'affirme jamais qu'un artisan est parti ou qu'un virement est effectué.");
            prompt.AppendLine("- Style professionnel, synthétique, fluide et COMPLET (termine toujours la 4e section proprement).");
            prompt.AppendLine();
            prompt.AppendLine("Structure toujours la réponse en 4 sections concises :");
            prompt.AppendLine("1. Verdict de Garantie & Clauses Applicables");
            prompt.AppendLine("2. Analyse Faits / Photo & Synthèse Financière");
            prompt.AppendLine("3. Pièces Nécessaires & Prochaines Étapes Gestionnaire");
            prompt.AppendLine("4. Proposition de Message Client (Empathique & Sans Engagement — D09)");
        }

        return prompt.ToString();
    }

    /// <summary>
    /// Prompt utilisateur compact (RAG clauses + verdict déterministe + photo) adapté à la limite 4096 tokens NPU.
    /// </summary>
    public static string BuildJulienAssurancesUserPrompt(
        InsuranceClaimInput input,
        InsuranceDecisionResult decision,
        DamagePhotoInfo? photo,
        string languageInstruction,
        bool isEn = false)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(decision);

        var matchedClauses = JulienAssurancesCorpus.RetrieveRelevantClauses(
            decision.Product,
            $"{input.Circumstances} {input.Question}",
            decision.Clauses,
            maxClauses: 6);

        var sb = new StringBuilder();
        sb.AppendLine(isEn
            ? "RESPONSE LANGUAGE: Write exclusively in English."
            : "LANGUE DE RÉPONSE : Rédige exclusivement en français.");
        sb.AppendLine();
        sb.AppendLine($"DOSSIER SINISTRE — {JulienAssurancesCorpus.BrandName} ({JulienAssurancesCorpus.CorpusReferenceId})");
        sb.AppendLine($"- Dossier : {decision.DossierId} | Assuré : {input.PolicyholderName}");
        sb.AppendLine($"- Produit : {JulienAssurancesCorpus.GetProductLabel(decision.Product, isEn)} | Formule : {JulienAssurancesCorpus.GetFormulaLabel(decision.Formula, isEn)}");

        var activeOptions = new List<string>();
        if (input.OptionContenuAuto) activeOptions.Add("CONTENU AUTO");
        if (input.OptionAssistancePanne) activeOptions.Add("ASSISTANCE PANNE 0 KM");
        if (input.OptionValeurMajoree) activeOptions.Add("VALEUR MAJORÉE");
        if (input.OptionHebergement) activeOptions.Add("HÉBERGEMENT");
        if (input.OptionValeurANeuf) activeOptions.Add("VALEUR À NEUF");
        sb.AppendLine($"- Options actives : {(activeOptions.Count > 0 ? string.Join(", ", activeOptions) : "Aucune")}");

        if (input.ClaimedAmountEur.HasValue)
            sb.AppendLine($"- Montant déclaré : {input.ClaimedAmountEur.Value:N0} €");
        if (input.FurnitureAgeYears.HasValue)
            sb.AppendLine($"- Âge du mobilier : {input.FurnitureAgeYears.Value} an(s)");
        if (input.EventBeforeEffectiveDate)
            sb.AppendLine("- Alerte date : fait générateur antérieur à la date d'effet (A02)");

        sb.AppendLine($"- Circonstances : {input.Circumstances.Trim()}");
        sb.AppendLine();

        sb.AppendLine("PRÉ-QUALIFICATION DÉTERMINISTE (MOTEUR DE RÈGLES LOCAL)");
        sb.AppendLine($"- Statut officiel : {JulienAssurancesCorpus.GetStatusDisplay(decision.Statut, isEn)} [{JulienAssurancesCorpus.GetStatusCode(decision.Statut)}]");
        sb.AppendLine($"- Événement qualifié : {decision.Evenement}");
        sb.AppendLine($"- Clauses retenues : {string.Join(", ", decision.Clauses)}");
        sb.AppendLine($"- Calcul déterministe (F03) : {decision.CalculDetaille}");
        sb.AppendLine($"- Motif métier : {decision.ExplicationDeterministe}");
        if (!string.IsNullOrWhiteSpace(decision.ConsigneUrgenceSecurite))
            sb.AppendLine($"- Urgence sécurité (D07) : {decision.ConsigneUrgenceSecurite}");
        if (decision.EscaladeRequise)
            sb.AppendLine($"- Escalade obligatoire (D08) : {decision.MotifEscalade}");
        sb.AppendLine($"- Pièces attendues : {string.Join(" ; ", decision.PiecesManquantes)}");
        sb.AppendLine($"- Prochaine action ({decision.ProchainActeur}) : {decision.ProchaineAction}");
        sb.AppendLine();

        sb.AppendLine("EXTRAITS RAG DU RÉFÉRENTIEL JA-OPS-2026-V1");
        foreach (var clause in matchedClauses)
        {
            sb.AppendLine($"- [{clause.Code}] {clause.Title} : {clause.Summary}");
        }
        sb.AppendLine();

        if (photo != null)
        {
            string photoSection = DamagePhotoAnalyzer.FormatPromptSection(photo, isEn ? "en" : "fr");
            if (!string.IsNullOrWhiteSpace(photoSection))
            {
                sb.AppendLine(photoSection.Trim());
                sb.AppendLine();
            }
        }

        if (!string.IsNullOrWhiteSpace(input.Question))
        {
            sb.AppendLine("QUESTION / INSTRUCTION DU GESTIONNAIRE");
            sb.AppendLine(input.Question.Trim());
            sb.AppendLine();
        }

        sb.AppendLine(isEn
            ? "Produce the 4-section claims handler assessment faithfully reflecting the deterministic verdict and clauses."
            : "Rédige la synthèse gestionnaire en 4 sections en respectant fidèlement le verdict déterministe, les calculs et les clauses ci-dessus.");

        return sb.ToString();
    }

    /// <summary>
    /// Méthode conservée pour compatibilité avec InsuranceDemo (mode console).
    /// </summary>
    public static string BuildSystemPrompt(string languageInstruction)
    {
        if (string.IsNullOrWhiteSpace(languageInstruction))
        {
            throw new ArgumentException("The language instruction cannot be empty.", nameof(languageInstruction));
        }

        var prompt = new StringBuilder();
        prompt.AppendLine("LANGUAGE REQUIREMENT");
        prompt.AppendLine(languageInstruction.Trim());
        prompt.AppendLine();
        prompt.AppendLine("You are an insurance claims evaluation assistant for field adjusters and claims managers at Julien Assurances (JA-OPS-2026-V1).");
        prompt.AppendLine("Rules:");
        prompt.AppendLine("- Base all conclusions strictly on the provided claim facts and documentation.");
        prompt.AppendLine("- Never invent injuries, damages, or policy conditions not present in the declaration (rule A08).");
        prompt.AppendLine();
        prompt.AppendLine("Always structure the answer using four translated sections:");
        prompt.AppendLine("1. Claim Summary & Identification");
        prompt.AppendLine("2. Liability & Coverage Assessment");
        prompt.AppendLine("3. Technical Damage & Cost Analysis");
        prompt.AppendLine("4. Action Plan & Next Steps");
        return prompt.ToString();
    }

    /// <summary>
    /// Méthode conservée pour compatibilité avec InsuranceDemo (mode console).
    /// </summary>
    public static string BuildUserPrompt(
        string claimJson,
        string question,
        string languageInstruction,
        DamagePhotoInfo? photo = null)
    {
        if (string.IsNullOrWhiteSpace(claimJson))
            throw new ArgumentException("The claim JSON data cannot be empty.", nameof(claimJson));
        if (string.IsNullOrWhiteSpace(languageInstruction))
            throw new ArgumentException("The language instruction cannot be empty.", nameof(languageInstruction));

        var prompt = new StringBuilder();
        prompt.AppendLine("RESPONSE LANGUAGE");
        prompt.AppendLine(languageInstruction.Trim());
        prompt.AppendLine();
        prompt.AppendLine("CLAIM DECLARATION DATA (JSON)");
        prompt.AppendLine("==================================================");
        prompt.AppendLine(claimJson.Trim());
        prompt.AppendLine("==================================================");
        prompt.AppendLine();

        if (photo != null)
        {
            string photoSection = DamagePhotoAnalyzer.FormatPromptSection(
                photo,
                languageInstruction.Contains("English", StringComparison.OrdinalIgnoreCase) ? "en" : "fr");
            if (!string.IsNullOrWhiteSpace(photoSection))
            {
                prompt.AppendLine(photoSection.Trim());
                prompt.AppendLine();
            }
        }

        if (!string.IsNullOrWhiteSpace(question))
        {
            prompt.AppendLine("SPECIFIC QUESTION / INSTRUCTION");
            prompt.AppendLine("==================================================");
            prompt.AppendLine(question.Trim());
            prompt.AppendLine("==================================================");
            prompt.AppendLine();
        }

        prompt.AppendLine("Analyze the claim declaration and photographic inspection evidence to produce a comprehensive evaluation following the 4 structured sections.");
        return prompt.ToString();
    }
}
