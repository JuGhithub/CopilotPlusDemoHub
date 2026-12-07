using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace CopilotPlusDemoHub.Demos.Insurance;

public record DamagePhotoInfo
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string InspectionReportFr { get; init; }
    public required string InspectionReportEn { get; init; }
    public string Domain { get; init; } = "AUTO";
    public string PhotoCategory { get; init; } = "CUSTOM_UPLOAD";
    public int? SeverityScore { get; init; } = 3;
    public bool? AdasAffected { get; init; } = true;
    public bool IsCustomUpload { get; init; } = false;
    public int Width { get; init; }
    public int Height { get; init; }
    public long FileSizeBytes { get; init; }
}

public static class DamagePhotoAnalyzer
{
    public static List<DamagePhotoInfo> GetDefaultSamplePhotos()
    {
        var list = new List<DamagePhotoInfo>();

        string pWater = ResolveImagePath("degat_des_eaux_parquet.jpg");
        if (File.Exists(pWater))
        {
            var (w, h, sz) = ReadImageMetadata(pWater);
            list.Add(new DamagePhotoInfo
            {
                FilePath = pWater,
                FileName = Path.GetFileName(pWater),
                Domain = "HABITATION",
                PhotoCategory = "WATER_DAMAGE",
                Title = "💧 Dégât des eaux : Parquet & Cloison [Exemple pré-annoté]",
                Description = "Habitation (C03) : Lames de parquet chêne gondolées, auréole d'humidité et plinthe décollée",
                Width = w,
                Height = h,
                FileSizeBytes = sz,
                SeverityScore = 3,
                AdasAffected = false,
                IsCustomUpload = false,
                InspectionReportFr =
                    "- Constat visuel Habitation (C03) : Gondolage net de plusieurs lames de parquet bois en pied de cloison, auréole sombre d'imbibition récente, peinture cloquée sur ~25 cm au-dessus de la plinthe.\n" +
                    "- Cohérence sinistre : Compatible avec un écoulement soudain au sol (fuite canalisation / raccord). Absence de moisissure ancienne noire généralisée.\n" +
                    "- Points à vérifier (A05/C03) : Confirmer la coupure de la fuite et distinguer sur le devis la remise en état parquet/peinture (couverte) de l'éventuelle réparation du tuyau (exclue).",
                InspectionReportEn =
                    "- Home visual inspection (C03): Distinct swelling of oak parquet planks along lower wall, fresh dark moisture halo, blistering paint up to ~25 cm above baseboard.\n" +
                    "- Claim consistency: Consistent with sudden floor-level water escape (pipe/hose leak). No widespread old black mold observed.\n" +
                    "- Verification points (A05/C03): Confirm leak shutoff and verify the quote separates covered flooring/paint restoration from excluded origin pipe repair."
            });
        }

        string pGlass = ResolveImagePath("baie_vitree_brisee.jpg");
        if (File.Exists(pGlass))
        {
            var (w, h, sz) = ReadImageMetadata(pGlass);
            list.Add(new DamagePhotoInfo
            {
                FilePath = pGlass,
                FileName = Path.GetFileName(pGlass),
                Domain = "HABITATION",
                PhotoCategory = "HOME_GLASS",
                Title = "🏠 Habitation : Baie vitrée fissurée [Exemple pré-annoté]",
                Description = "Habitation (C06) : Double vitrage immobilier fracturé en étoile, châssis aluminium intact",
                Width = w,
                Height = h,
                FileSizeBytes = sz,
                SeverityScore = 2,
                AdasAffected = false,
                IsCustomUpload = false,
                InspectionReportFr =
                    "- Constat visuel Habitation (C06) : Vitrage fixe / coulissant de baie vitrée présentant une fissuration radiale nette sur le panneau principal. Châssis et menuiserie non forcés.\n" +
                    "- Éligibilité C06 : Élément vitré immobilier fixe éligible au Bris de glace immobilier (hors exclusions TV/vaisselle/mobilier).\n" +
                    "- Recommandation : Sécuriser les éclats et valider le devis de remplacement double vitrage (franchise 90 € en CONFORT/SÉRÉNITÉ).",
                InspectionReportEn =
                    "- Home visual inspection (C06): Fixed/sliding patio door glass showing clear radial fracture across main double-glazed pane. Aluminum frame intact with no pry marks.\n" +
                    "- C06 eligibility: Fixed architectural glass eligible under Home Glass Breakage (not excluded TV/furniture glass).\n" +
                    "- Recommendation: Secure sharp edges and validate double-glazing replacement quote (€90 deductible under CONFORT/SÉRÉNITÉ)."
            });
        }

        string p1 = ResolveImagePath("choc_arriere_suv.jpg");
        if (File.Exists(p1))
        {
            var (w, h, sz) = ReadImageMetadata(p1);
            list.Add(new DamagePhotoInfo
            {
                FilePath = p1,
                FileName = Path.GetFileName(p1),
                Domain = "AUTO",
                PhotoCategory = "AUTO_COLLISION",
                Title = "🚗 Auto : Choc Arrière SUV [Exemple pré-annoté]",
                Description = "Auto (B06) : Impact arrière droit, enfoncement hayon, pare-chocs et capteurs recul",
                Width = w,
                Height = h,
                FileSizeBytes = sz,
                SeverityScore = 3,
                AdasAffected = true,
                IsCustomUpload = false,
                InspectionReportFr =
                    "- Éléments visibles endommagés : Pare-chocs arrière polypropylène fendu et déformé côté droit ; hayon inférieur enfoncé (déformation ~12 cm) ; bloc optique arrière droit fêlé ; capteurs ultrasons de recul arrachés de leur logement.\n" +
                    "- Compatibilité cinématique : Impact direct perpendiculaire par l'arrière, cohérent avec une collision arrière à l'arrêt.\n" +
                    "- Diagnostic ADAS : Désalignement probable du radar anti-collision arrière et faisceau de stationnement endommagé. Étalonnage et géométrie obligatoires en carrosserie agréée.",
                InspectionReportEn =
                    "- Visible damaged parts: Polypropylene rear bumper cracked and deformed on right side; lower tailgate indented (~12 cm depression); right rear light cluster lens broken; ultrasonic parking sensors dislodged.\n" +
                    "- Kinematic consistency: Direct perpendicular rear impact consistent with rear-end collision while stopped.\n" +
                    "- ADAS assessment: High probability of rear radar misalignment and harness pinching. Mandatory recalibration in certified body shop."
            });
        }

        string p2 = ResolveImagePath("capteur_radar_adas.jpg");
        if (File.Exists(p2))
        {
            var (w, h, sz) = ReadImageMetadata(p2);
            list.Add(new DamagePhotoInfo
            {
                FilePath = p2,
                FileName = Path.GetFileName(p2),
                Domain = "AUTO",
                PhotoCategory = "AUTO_COLLISION",
                Title = "🚗 Auto : Zoom Capteur ADAS / Angle [Exemple pré-annoté]",
                Description = "Auto (B06) : Bouclier thermoplastique déchiré, capteur d'angle délogé",
                Width = w,
                Height = h,
                FileSizeBytes = sz,
                SeverityScore = 3,
                AdasAffected = true,
                IsCustomUpload = false,
                InspectionReportFr =
                    "- Éléments visibles endommagés : Déchirure du bouclier plastique d'angle, support de platine radar anti-angle mort tordu, capteur ultrasonique suspendu par son faisceau électrique dénudé.\n" +
                    "- Compatibilité cinématique : Point d'impact focalisé sur la traverse basse droite.\n" +
                    "- Diagnostic ADAS : Remplacement impératif du support radar, contrôle du faisceau multiplexé et réétalonnage statique + dynamique.",
                InspectionReportEn =
                    "- Visible damaged parts: Corner plastic bumper torn open, blind-spot radar bracket twisted, ultrasonic transducer dangling from exposed wiring harness.\n" +
                    "- Kinematic consistency: Focal impact point on lower right reinforcement beam.\n" +
                    "- ADAS assessment: Imperative bracket replacement, wiring continuity test, and static + dynamic calibration."
            });
        }

        return list;
    }

    public static DamagePhotoInfo? FindSamplePhotoByFileName(IEnumerable<DamagePhotoInfo> samples, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        return samples.FirstOrDefault(p => p.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));
    }

    public static DamagePhotoInfo AnalyzeCustomPhoto(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Photo introuvable", filePath);
        }

        var (w, h, sz) = ReadImageMetadata(filePath);
        string name = Path.GetFileName(filePath);
        string ext = Path.GetExtension(filePath).TrimStart('.').ToUpperInvariant();
        string qualityCheckFr = (w >= 800 && h >= 600)
            ? "Résolution exploitable pour examen gestionnaire / expert (A03)."
            : "Résolution réduite — demander si besoin une photo plus nette et une vue d'ensemble (A03).";
        string qualityCheckEn = (w >= 800 && h >= 600)
            ? "Resolution suitable for adjuster / claims review (A03)."
            : "Low resolution — request a sharper close-up and overview photo if needed (A03).";

        return new DamagePhotoInfo
        {
            FilePath = filePath,
            FileName = name,
            Domain = "EXTERNE",
            Title = $"Photo Importée : {name}",
            Description = $"Pièce photographique locale ({ext}, {w}x{h} px, {Math.Max(1, sz / 1024)} Ko) — non transférée au cloud (A07)",
            Width = w,
            Height = h,
            FileSizeBytes = sz,
            SeverityScore = null,
            AdasAffected = null,
            IsCustomUpload = true,
            InspectionReportFr =
                $"- Métadonnées techniques : Fichier image importé localement ({w}x{h} px, {Math.Max(1, sz / 1024)} Ko). {qualityCheckFr}\n" +
                "- Évaluation visuelle (règle A08) : Document joint au dossier. Aucune conclusion technique ni chiffrage inventé à partir des seules métadonnées du fichier.\n" +
                "- Recommandation : Examen visuel contradictoire et chiffrage des dommages requis par un gestionnaire ou expert d'assurance qualifié (A05 / D10).",
            InspectionReportEn =
                $"- Technical metadata: Locally imported image file ({w}x{h} px, {Math.Max(1, sz / 1024)} KB). {qualityCheckEn}\n" +
                "- Visual evaluation (rule A08): Document attached to claim. No fabricated damage assessment derived from image metadata alone.\n" +
                "- Recommendation: Physical inspection and damage appraisal by a certified insurance adjuster required (A05 / D10)."
        };
    }

    public static string FormatPromptSection(DamagePhotoInfo? photo, string language)
    {
        if (photo == null) return string.Empty;

        bool isEn = language.Equals("en", StringComparison.OrdinalIgnoreCase);

        string severityText = photo.SeverityScore.HasValue
            ? $"{photo.SeverityScore.Value}/5"
            : (isEn ? "Not assessed (External photograph)" : "Non évalué (Photographie externe)");

        string adasText = photo.AdasAffected.HasValue
            ? (photo.AdasAffected.Value
                ? (isEn ? "Yes (Sensors & Radar impacted)" : "Oui (Capteurs & Radar concernés)")
                : (isEn ? "Not applicable / None" : "Non concerné / Aucun"))
            : (isEn ? "Not assessed (Requires physical technical inspection)" : "Non évalué (Examen contradictoire requis)");

        string originBadge = photo.IsCustomUpload
            ? (isEn ? "User Imported Photo (Non-assessed external claim asset)" : "Photo importée par l'utilisateur (Pièce externe non pré-évaluée)")
            : (isEn ? "Pedagogical Benchmark Sample (Pre-annotated reference)" : "Exemple de référence pré-annoté (Dossier pédagogique)");

        if (isEn)
        {
            return $@"
PHOTOGRAPHIC DAMAGE EVIDENCE (INSPECTED LOCALLY)
==================================================
Photo: {photo.Title} ({photo.FileName}) [{originBadge}]
Resolution: {photo.Width}x{photo.Height} px | Size: {photo.FileSizeBytes / 1024} KB | Severity Indicator: {severityText}
ADAS / Technical Impact: {adasText}

Visual Inspection Findings:
{photo.InspectionReportEn}
==================================================";
        }

        return $@"
PREUVES PHOTOGRAPHIQUES DES DOMMAGES (EXPERTISE LOCALE)
==================================================
Photo : {photo.Title} ({photo.FileName}) [{originBadge}]
Résolution : {photo.Width}x{photo.Height} px | Taille : {photo.FileSizeBytes / 1024} Ko | Indice de gravité : {severityText}
Impact ADAS / Technique : {adasText}

Rapport de constat visuel :
{photo.InspectionReportFr}
==================================================";
    }

    private static (int width, int height, long size) ReadImageMetadata(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            long sz = fi.Length;
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count > 0)
            {
                var frame = decoder.Frames[0];
                return (frame.PixelWidth, frame.PixelHeight, sz);
            }
            return (800, 600, sz);
        }
        catch
        {
            return (800, 600, 0);
        }
    }

    public static string ResolveImagePath(string fileName)
    {
        string direct = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "Images", "Insurance", fileName);
        if (File.Exists(direct)) return direct;

        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        for (int i = 0; i < 6 && dir != null; i++)
        {
            string test = Path.Combine(dir, "Data", "Images", "Insurance", fileName);
            if (File.Exists(test)) return test;
            dir = Path.GetDirectoryName(dir);
        }

        return direct;
    }
}
