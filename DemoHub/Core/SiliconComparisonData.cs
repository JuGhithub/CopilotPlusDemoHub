using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CopilotPlusDemoHub.Core;

public sealed record SiliconComparisonEntry
{
    public required string Category { get; init; } // "business", "silicon", "governance"
    public required string Icon { get; init; }
    public required string NameFr { get; init; }
    public required string NameEn { get; init; }
    public required string Models { get; init; }
    public required string CpuFr { get; init; }
    public required string CpuEn { get; init; }
    public required string GpuFr { get; init; }
    public required string GpuEn { get; init; }
    public required string NpuFr { get; init; }
    public required string NpuEn { get; init; }
    public required string RecommendationFr { get; init; }
    public required string RecommendationEn { get; init; }
    public required string PitchFr { get; init; }
    public required string PitchEn { get; init; }
    public required string PrimarySilicon { get; init; } // "NPU", "GPU", "CPU"
}

public static class SiliconComparisonData
{
    public static IReadOnlyList<SiliconComparisonEntry> Entries { get; } =
    [
        // 1. BUSINESS USE CASES
        new()
        {
            Category = "business",
            Icon = "🏢",
            NameFr = "Opérations & CVC",
            NameEn = "Operations & HVAC",
            Models = "Phi-4-mini (Foundry Local)",
            CpuFr = "Solution de repli universelle, mais chauffe vite et consomme la batterie sur le terrain.",
            CpuEn = "Universal fallback, but heats up quickly and drains battery during field operations.",
            GpuFr = "Bon débit en rafale et prefill rapide, mais consommation élevée (20–35 W) et ventilation audible.",
            GpuEn = "Fast burst throughput and quick prefill, but high power draw (20–35 W) and audible fan noise.",
            NpuFr = "Optimal sur le terrain : inférence fluide à ~3–8 W, silencieux, autonomie préservée.",
            NpuEn = "Optimal in the field: smooth ~3–8 W inference, silent operation, full-day battery life.",
            RecommendationFr = "⚡ NPU recommandé",
            RecommendationEn = "⚡ NPU Recommended",
            PitchFr = "Maintenance terrain déconnectée sans vider la batterie.",
            PitchEn = "Offline field maintenance without draining battery.",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "business",
            Icon = "⚙️",
            NameFr = "Ingénierie & RAG",
            NameEn = "Engineering & RAG",
            Models = "RAG Local + Phi-4-mini",
            CpuFr = "Recherche lexicale / indexation rapide ; génération lente sur de longs extraits.",
            CpuEn = "Fast lexical indexing/retrieval; slower generation on long technical excerpts.",
            GpuFr = "Excellent sur de très longs prompts techniques (prefill rapide des extraits RAG).",
            GpuEn = "Excellent on very long technical prompts (fast prefill over RAG excerpts).",
            NpuFr = "Très efficace en usage continu discret (fenêtrage RAG maîtrisé sous 4096 tokens NPU).",
            NpuEn = "Very efficient for continuous quiet usage (RAG chunking kept under the 4096-token NPU limit).",
            RecommendationFr = "⚡ NPU (ou 🎮 GPU gros contextes)",
            RecommendationEn = "⚡ NPU (or 🎮 GPU large contexts)",
            PitchFr = "Recherche documentaire industrielle 100 % souveraine hors cloud.",
            PitchEn = "100% sovereign industrial documentation search with zero cloud.",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "business",
            Icon = "📋",
            NameFr = "Assurance Sinistres (Julien Assurances)",
            NameEn = "Insurance Claims (Julien Assurances)",
            Models = "Règles C# (JA-OPS-2026-V1) + RAG + Phi-4-mini",
            CpuFr = "Indispensable pour le moteur déterministe (< 1 ms) : clauses, vétusté C12, plafonds, franchises F03 et contrôle photo.",
            CpuEn = "Essential for the deterministic engine (< 1 ms): clauses, C12 depreciation, caps, F03 deductibles, and photo checks.",
            GpuFr = "Rapide pour le prefill du dossier complet + clauses en pic de charge.",
            GpuEn = "Fast prefill for full claim files and clause sets under burst load.",
            NpuFr = "Idéal pour le poste gestionnaire toute la journée : rédaction synthèses & messages clients D09 sans chauffe ni cloud (RGPD A07).",
            NpuEn = "Ideal for all-day claims handler workstations: local synthesis & D09 client drafts with zero cloud (GDPR A07).",
            RecommendationFr = "💻 CPU (Règles) + ⚡ NPU (Phi-4)",
            RecommendationEn = "💻 CPU (Rules) + ⚡ NPU (Phi-4)",
            PitchFr = "Zéro hallucination chiffrée (CPU) + rédaction IA locale sobre (NPU).",
            PitchEn = "Zero numeric hallucination (CPU) + efficient local AI drafting (NPU).",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "business",
            Icon = "💼",
            NameFr = "Services Financiers",
            NameEn = "Financial Services",
            Models = "Calculs déterministes C# + Phi-4-mini",
            CpuFr = "Indispensable pour l'exactitude mathématique des ratios (EBE, marge, levier dette).",
            CpuEn = "Essential for mathematically exact ratios (EBITDA, margin, debt leverage).",
            GpuFr = "Très réactif pour générer ponctuellement la synthèse d'un dossier volumineux.",
            GpuEn = "Very responsive for ad-hoc synthesis of large financial filings.",
            NpuFr = "Optimal pour les analystes mobiles sur dossiers M&A confidentiels hors-ligne.",
            NpuEn = "Optimal for mobile analysts working on confidential M&A dossiers offline.",
            RecommendationFr = "💻 CPU (Calculs) + ⚡ NPU (Synthèse)",
            RecommendationEn = "💻 CPU (Math) + ⚡ NPU (Synthesis)",
            PitchFr = "Calculs financiers exacts et synthèse confidentielle 100 % sur le PC.",
            PitchEn = "Exact financial math and confidential synthesis 100% on-device.",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "business",
            Icon = "🩺",
            NameFr = "Consultation Médicale",
            NameEn = "Medical Consultation",
            Models = "SLM Phi-4-mini • NLU • Agentique",
            CpuFr = "Orchestration du workflow agentique et pré-traitement NLU structuré.",
            CpuEn = "Agentic workflow orchestration and structured NLU pre-processing.",
            GpuFr = "Rapide pour enchaîner plusieurs appels SLM dans un pipeline multi-étapes.",
            GpuEn = "Fast when chaining multiple SLM calls in a multi-step agentic pipeline.",
            NpuFr = "Idéal en cabinet médical : silence absolu, zéro cloud, secret médical préservé.",
            NpuEn = "Ideal in medical offices: dead silent, zero cloud, full patient confidentiality.",
            RecommendationFr = "⚡ NPU (ou 🎮 GPU multi-étapes)",
            RecommendationEn = "⚡ NPU (or 🎮 GPU multi-step)",
            PitchFr = "Comparer SLM, NLU et Agentique en local avec confidentialité santé totale.",
            PitchEn = "Compare SLM, NLU, and Agentic workflows locally with full health privacy.",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "business",
            Icon = "🔀",
            NameFr = "IA Hybride (Local & Azure OpenAI)",
            NameEn = "Hybrid AI (Local & Azure OpenAI)",
            Models = "Phi-4-mini Local + Quality Gate + Azure OpenAI",
            CpuFr = "Exécution du Quality Gate et du routage gouverné vers Azure OpenAI.",
            CpuEn = "Runs the Quality Gate and governed routing toward Azure OpenAI.",
            GpuFr = "Accélère les tâches locales complexes avant escalade éventuelle.",
            GpuEn = "Accelerates complex local tasks prior to optional cloud escalation.",
            NpuFr = "Cœur du modèle économique Local-First : ~80 % des requêtes à coût marginal nul sur le PC.",
            NpuEn = "Core of Local-First economics: ~80% of requests handled at zero marginal API cost on-device.",
            RecommendationFr = "⚡ NPU + ☁️ Azure OpenAI",
            RecommendationEn = "⚡ NPU + ☁️ Azure OpenAI",
            PitchFr = "Réduire fortement la facture API cloud en gardant la puissance frontier.",
            PitchEn = "Slash cloud API bills while preserving frontier capabilities when needed.",
            PrimarySilicon = "NPU"
        },

        // 2. SILICON & MULTIMODAL
        new()
        {
            Category = "silicon",
            Icon = "🔋",
            NameFr = "Benchmark Watts & Énergie",
            NameEn = "Power & Energy Benchmark",
            Models = "Phi-4-mini + Télémétrie énergie",
            CpuFr = "Référence « avant » : débit plus faible et coût énergétique (Joules/token) élevé.",
            CpuEn = "Baseline 'before': lower throughput and higher energy cost (Joules/token).",
            GpuFr = "Référence « vitesse brute » : souvent le plus rapide en tok/s, mais pics de Watts élevés.",
            GpuEn = "Raw speed baseline: often highest tok/s, but high Wattage spikes.",
            NpuFr = "Star de la démo : meilleur ratio Tokens / Joule, très basse puissance, autonomie maximale.",
            NpuEn = "Star of the demo: best Tokens/Joule ratio, ultra-low power draw, maximum battery life.",
            RecommendationFr = "⚡ NPU vs 🎮 GPU vs 💻 CPU",
            RecommendationEn = "⚡ NPU vs 🎮 GPU vs 💻 CPU",
            PitchFr = "Preuve chiffrée en direct de l'efficacité énergétique du NPU.",
            PitchEn = "Live quantified proof of NPU power efficiency.",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "silicon",
            Icon = "🧪",
            NameFr = "Laboratoire Olive AI",
            NameEn = "Olive AI Optimization Lab",
            Models = "Microsoft Olive (ONNX / INT4 / FP16)",
            CpuFr = "Exécute le pipeline d'optimisation et sert de référence FP32 non quantifiée.",
            CpuEn = "Runs the optimization pipeline and serves as the unquantized FP32 baseline.",
            GpuFr = "Bénéficie fortement des graphes ONNX FP16 compilés pour DirectML.",
            GpuEn = "Strongly benefits from ONNX FP16 graphs compiled for DirectML.",
            NpuFr = "Cible clé de la quantification INT4 / OpenVINO pour l'exécution basse consommation.",
            NpuEn = "Key target of INT4 / OpenVINO quantization for low-power execution.",
            RecommendationFr = "⚡ NPU / 🎮 GPU",
            RecommendationEn = "⚡ NPU / 🎮 GPU",
            PitchFr = "Montrer que l'optimisation logicielle (Olive) libère tout le potentiel du silicium.",
            PitchEn = "Show how software optimization (Olive) unlocks silicon performance.",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "silicon",
            Icon = "🎙️",
            NameFr = "Transcription Vocale (Whisper)",
            NameEn = "Voice Transcription (Whisper)",
            Models = "Whisper-large-v3-turbo (OpenVINO) + VoxCeleb (ONNX)",
            CpuFr = "Nécessaire pour la capture micro, le découpage audio et le fallback diarisation.",
            CpuEn = "Needed for microphone capture, audio chunking, and diarization fallback.",
            GpuFr = "Accélère la diarisation (DirectML) et le traitement batch de longs fichiers audio.",
            GpuEn = "Accelerates speaker diarization (DirectML) and long batch audio files.",
            NpuFr = "Cas d'usage roi du NPU : transcription continue d'une réunion d'1h+ sans chauffer ni saturer le PC.",
            NpuEn = "Killer NPU use case: continuous 1h+ meeting transcription with zero fan noise or CPU lag.",
            RecommendationFr = "⚡ NPU Roi (Always-On Audio)",
            RecommendationEn = "⚡ NPU King (Always-On Audio)",
            PitchFr = "Audio temps réel permanent en réunion sans impact sur Teams/Office.",
            PitchEn = "Continuous real-time meeting audio without slowing down Teams/Office.",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "silicon",
            Icon = "🎬",
            NameFr = "Studio Avatar Cartoon 3D",
            NameEn = "Cartoon 3D Avatar Studio",
            Models = "LCM DreamShaper + LoRA Cartoon 3D (OpenVINO GenAI)",
            CpuFr = "Mode comparatif fonctionnel mais très lent sur diffusion + LoRA (~25 s par portrait).",
            CpuEn = "Functional comparison mode, but very slow for diffusion + LoRA (~25 s per portrait).",
            GpuFr = "Roi de la démo : ~0,87 s par portrait Cartoon 3D 512×512 (28× plus rapide que le CPU) grâce à l'iGPU Intel Arc 140V.",
            GpuEn = "Star of the demo: ~0.87 s per 512x512 Cartoon 3D portrait (28x faster than CPU) on Intel Arc 140V iGPU.",
            NpuFr = "Non adapté aux graphes LoRA dynamiques OpenVINO INT8 ; déporté automatiquement vers l'iGPU Intel Arc.",
            NpuEn = "Not suited for dynamic OpenVINO INT8 LoRA graphs; automatically routed to Intel Arc iGPU.",
            RecommendationFr = "🎮 GPU Intel Arc (~0,9 s • 28× vs CPU)",
            RecommendationEn = "🎮 Intel Arc GPU (~0.9 s • 28x vs CPU)",
            PitchFr = "Filtre portrait Cartoon 3D qualité studio en < 1 seconde, 100 % local.",
            PitchEn = "Studio-grade Cartoon 3D portrait filter in under 1 second, 100% local.",
            PrimarySilicon = "GPU"
        },
        new()
        {
            Category = "silicon",
            Icon = "🧹",
            NameFr = "Gomme Magique & Inpainting",
            NameEn = "Magic Eraser & Inpainting",
            Models = "YOLOv8n-Seg + Big-LaMa FFC (OpenVINO NPU / CPU)",
            CpuFr = "Solution de repli universelle (~1,7 s pour reconstruire un grand objet).",
            CpuEn = "Universal fallback (~1.7 s to reconstruct a large object).",
            GpuFr = "Segmentation DirectML très rapide ; inpainting Big-LaMa exécuté sur NPU/CPU.",
            GpuEn = "Very fast DirectML segmentation; Big-LaMa inpainting offloaded to NPU/CPU.",
            NpuFr = "Pipeline 100 % NPU (~14 ms détourage + ~198 ms Big-LaMa FFC : 8,6× plus rapide que le CPU, qualité Photoshop même sur gros objets).",
            NpuEn = "100% NPU pipeline (~14 ms segmentation + ~198 ms Big-LaMa FFC: 8.6x faster than CPU, Photoshop-grade even on large objects).",
            RecommendationFr = "⚡ 100 % NPU (YOLO + Big-LaMa)",
            RecommendationEn = "⚡ 100% NPU (YOLO + Big-LaMa)",
            PitchFr = "Retouche IA et suppression d'objets instantanées hors-ligne.",
            PitchEn = "Instant offline AI object removal and photo retouching.",
            PrimarySilicon = "NPU"
        },
        new()
        {
            Category = "silicon",
            Icon = "📑",
            NameFr = "Studio PDF & OCR Souverain",
            NameEn = "Sovereign PDF & OCR Studio",
            Models = "PP-OCRv4 (ONNX DirectML / OpenVINO) + Phi-4",
            CpuFr = "Extraction PDF texte natif, découpage pages et structuration finale.",
            CpuEn = "Native PDF text extraction, page splitting, and final formatting.",
            GpuFr = "Très performant pour l'OCR intensif sur gros lots de documents scannés (DirectML).",
            GpuEn = "High throughput for intensive OCR on large batches of scanned pages (DirectML).",
            NpuFr = "Idéal pour l'OCR continu discret couplé à la synthèse Phi-4 sur documents sensibles.",
            NpuEn = "Ideal for quiet continuous OCR paired with Phi-4 synthesis on sensitive files.",
            RecommendationFr = "🎮 GPU (OCR batch) + ⚡ NPU (Synthèse)",
            RecommendationEn = "🎮 GPU (Batch OCR) + ⚡ NPU (Synthesis)",
            PitchFr = "Dématérialisation et extraction structurée zéro-cloud.",
            PitchEn = "Zero-cloud document digitization and structured extraction.",
            PrimarySilicon = "GPU"
        },
        new()
        {
            Category = "silicon",
            Icon = "🛡️",
            NameFr = "Contrôle d'Accès & Anti-Spoof",
            NameEn = "Access Control & Anti-Spoof",
            Models = "YOLOv8s-World (OpenVINO / DirectML)",
            CpuFr = "Capture webcam et logique sécurité ; trop lourd seul en flux continu.",
            CpuEn = "Webcam capture and security logic; too heavy alone for continuous video.",
            GpuFr = "Haut FPS sur flux vidéo lourd.",
            GpuEn = "High FPS on demanding video streams.",
            NpuFr = "Cas d'usage roi « Always-On Vision » : analyse caméra continue sans mobiliser CPU ni GPU.",
            NpuEn = "Killer 'Always-On Vision' use case: continuous camera monitoring with zero CPU/GPU drag.",
            RecommendationFr = "⚡ NPU Roi (Always-On Vision)",
            RecommendationEn = "⚡ NPU King (Always-On Vision)",
            PitchFr = "Vision sécurité continue en arrière-plan sans ralentir le poste.",
            PitchEn = "Continuous background security vision without slowing down the PC.",
            PrimarySilicon = "NPU"
        },

        // 3. GOVERNANCE & IT CONTROL
        new()
        {
            Category = "governance",
            Icon = "🛡️",
            NameFr = "Télémétrie, Audit Flotte & Isolation MXC",
            NameEn = "Fleet Telemetry, Audit & MXC Isolation",
            Models = "SQLite + Microsoft.Mxc.Sdk v1.1.0",
            CpuFr = "100 % CPU : journal d'audit SQLite, KPI FinOps/ESG, export CSV/SIEM et suivi d'isolation Microsoft MXC.",
            CpuEn = "100% CPU: SQLite audit log, FinOps/ESG KPIs, CSV/SIEM export, and Microsoft MXC isolation tracking.",
            GpuFr = "Non utilisé pour l'exécution (suivi uniquement en KPI d'usage).",
            GpuEn = "Not used for execution (tracked as usage KPI only).",
            NpuFr = "Non utilisé pour l'exécution (taux d'adoption NPU et économies suivis en KPI).",
            NpuEn = "Not used for execution (NPU adoption rate and savings tracked as KPI).",
            RecommendationFr = "💻 CPU • Gouvernance DSI/RSSI",
            RecommendationEn = "💻 CPU • CIO/CISO Governance",
            PitchFr = "Preuve chiffrée d'adoption NPU, ROI cloud, bilan ESG et isolation MXC.",
            PitchEn = "Quantified proof of NPU adoption, cloud ROI, ESG savings, and MXC containment.",
            PrimarySilicon = "CPU"
        }
    ];

    public static string ToMarkdown(bool isEn)
    {
        var sb = new StringBuilder();
        sb.AppendLine(isEn
            ? "# Copilot+ PC Demo Hub — CPU / GPU / NPU Comparison Matrix"
            : "# Copilot+ PC Demo Hub — Tableau Comparatif CPU / GPU / NPU");
        sb.AppendLine();
        sb.AppendLine(isEn
            ? "| Demo | Models | CPU | GPU | NPU | Recommendation & Pitch |"
            : "| Démo | Modèles | CPU | GPU | NPU | Recommandation & Pitch |");
        sb.AppendLine("| :--- | :--- | :--- | :--- | :--- | :--- |");

        foreach (var e in Entries)
        {
            string name = isEn ? $"{e.Icon} {e.NameEn}" : $"{e.Icon} {e.NameFr}";
            string cpu = isEn ? e.CpuEn : e.CpuFr;
            string gpu = isEn ? e.GpuEn : e.GpuFr;
            string npu = isEn ? e.NpuEn : e.NpuFr;
            string rec = isEn ? $"**{e.RecommendationEn}** — {e.PitchEn}" : $"**{e.RecommendationFr}** — {e.PitchFr}";
            sb.AppendLine($"| {name} | `{e.Models}` | {cpu} | {gpu} | {npu} | {rec} |");
        }

        return sb.ToString();
    }
}
