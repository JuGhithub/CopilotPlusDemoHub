using System.Linq;
using System.Text.Json;
using CopilotPlusDemoHub.Demos.Insurance;
using Xunit;

namespace DemoHub.Tests;

public class InsuranceRulesEngineTests
{
    [Fact]
    public void F03_S004_AutoGlassReplacement_ComputesExactNetEstimate()
    {
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S004",
            Product = InsuranceProduct.Auto,
            Formula = InsuranceFormula.AutoEquilibre,
            ClaimedAmountEur = 680m,
            Circumstances = "Remplacement pare-brise fissuré suite à projection de gravillon."
        });

        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, decision.Statut);
        Assert.Equal(75m, decision.FranchiseEur);
        Assert.Equal(605m, decision.MontantEstimeEur);
        Assert.Contains("B03", decision.Clauses);
    }

    [Fact]
    public void F03_S041_HomeGlassBreakage_ComputesExactNetEstimate()
    {
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S041",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 1100m,
            Circumstances = "Baie vitrée double vitrage fissurée suite à un choc."
        });

        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, decision.Statut);
        Assert.Equal(90m, decision.FranchiseEur);
        Assert.Equal(1010m, decision.MontantEstimeEur);
        Assert.Contains("C06", decision.Clauses);
    }

    [Fact]
    public void F03_S045_HomeElectricalSurge_AppliesCap3000BeforeDeductible150()
    {
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S045",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabSerenite,
            ClaimedAmountEur = 4200m,
            Circumstances = "Surtension réseau attestée ayant détruit 3 appareils électroménagers."
        });

        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, decision.Statut);
        Assert.Equal(3000m, decision.PlafondAppliqueEur);
        Assert.Equal(150m, decision.FranchiseEur);
        Assert.Equal(2850m, decision.MontantEstimeEur);
        Assert.Contains("C07", decision.Clauses);
    }

    [Fact]
    public void S031_WaterDamageParquet_CoveredWith180Deductible()
    {
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S031",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabEssentielle,
            ClaimedAmountEur = 2300m,
            Circumstances = "Fuite soudaine d'une canalisation intérieure ayant endommagé le parquet du salon."
        });

        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, decision.Statut);
        Assert.Equal(180m, decision.FranchiseEur);
        Assert.Equal(2120m, decision.MontantEstimeEur);
        Assert.Contains("C03", decision.Clauses);
    }

    [Fact]
    public void S032_OriginPipeRepair_ExcludedUnderC03()
    {
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S032",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 480m,
            Circumstances = "Demande de prise en charge de la facture du plombier pour réparer le tuyau à l'origine de la fuite."
        });

        Assert.Equal(InsuranceDecisionStatus.NonPrisEnCharge, decision.Statut);
        Assert.Null(decision.MontantEstimeEur);
        Assert.Contains("C03", decision.Clauses);
    }

    [Fact]
    public void S033_S034_S035_LeakDetection_VariesByHomeFormula()
    {
        var ess = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabEssentielle,
            ClaimedAmountEur = 400m,
            Circumstances = "Facture de recherche de fuite par un professionnel."
        });
        Assert.Equal(InsuranceDecisionStatus.NonPrisEnCharge, ess.Statut);

        var conf = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 700m,
            Circumstances = "Facture de recherche de fuite par un professionnel."
        });
        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, conf.Statut);
        Assert.Equal(500m, conf.MontantEstimeEur);

        var ser = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabSerenite,
            ClaimedAmountEur = 1100m,
            Circumstances = "Facture de recherche de fuite par un professionnel."
        });
        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, ser.Statut);
        Assert.Equal(1100m, ser.MontantEstimeEur);
    }

    [Fact]
    public void S058_WaterDamageAffectingNeighbor_RequiresConfirmationAndEscalation()
    {
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S058",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 3000m,
            Circumstances = "Fuite active du lave-linge ayant causé une infiltration au plafond du voisin du dessous."
        });

        Assert.Equal(InsuranceDecisionStatus.AConfirmer, decision.Statut);
        Assert.True(decision.EscaladeRequise);
        Assert.NotNull(decision.ConsigneUrgenceSecurite);
        Assert.Null(decision.MontantEstimeEur);
        Assert.Contains("C13", decision.Clauses);
    }

    [Fact]
    public void S001_Vs_S002_AutoCollision_PremiumCovered_BaseRefused()
    {
        var premium = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            Product = InsuranceProduct.Auto,
            Formula = InsuranceFormula.AutoPremium,
            ClaimedAmountEur = 3200m,
            Circumstances = "Collision arrière SUV, pare-chocs et hayon endommagés."
        });
        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, premium.Statut);
        Assert.Equal(450m, premium.FranchiseEur);
        Assert.Equal(2750m, premium.MontantEstimeEur);

        var baseContract = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            Product = InsuranceProduct.Auto,
            Formula = InsuranceFormula.AutoBase,
            ClaimedAmountEur = 2400m,
            Circumstances = "Collision contre un pilier en reculant, pare-chocs arrière endommagé."
        });
        Assert.Equal(InsuranceDecisionStatus.NonPrisEnCharge, baseContract.Statut);
        Assert.Contains("B06", baseContract.Clauses);
    }

    [Fact]
    public void S005_AutoWingMirror_ExcludedFromGlassBreakageB03()
    {
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S005",
            Product = InsuranceProduct.Auto,
            Formula = InsuranceFormula.AutoEquilibre,
            ClaimedAmountEur = 420m,
            Circumstances = "Rétroviseur extérieur droit cassé sur un parking."
        });

        Assert.Equal(InsuranceDecisionStatus.NonPrisEnCharge, decision.Statut);
        Assert.Contains("B03", decision.Clauses);
    }

    [Fact]
    public void C12_S056_And_S057_FurnitureDepreciation_Applies10PctPerYearCappedAt60Pct()
    {
        // S056: 4 ans = 40% vétusté -> 1000 * 60% = 600 - 250 franchise Vol = 350 €
        var s056 = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S056",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 1000m,
            FurnitureAgeYears = 4,
            Circumstances = "Cambriolage avec effraction caractérisée et dépôt de plainte, mobilier volé."
        });
        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, s056.Statut);
        Assert.Equal(40m, s056.VetustePourcent);
        Assert.Equal(350m, s056.MontantEstimeEur);

        // S057: 12 ans = plafonné à 60% -> 1000 * 40% = 400 - 180 franchise DDE = 220 €
        var s057 = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S057",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabConfort,
            ClaimedAmountEur = 1000m,
            FurnitureAgeYears = 12,
            Circumstances = "Fuite soudaine d'eau ayant détruit un meuble."
        });
        Assert.Equal(InsuranceDecisionStatus.PrisEnChargeEnPrincipe, s057.Statut);
        Assert.Equal(60m, s057.VetustePourcent);
        Assert.Equal(220m, s057.MontantEstimeEur);
    }

    [Fact]
    public void A08_S054_UndeclaredJewelry_And_MissingFormula_NeverInventPayout()
    {
        var jewelry = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S054",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabSerenite,
            ClaimedAmountEur = 6500m,
            Circumstances = "Cambriolage avec effraction, bijou de 6500 € non déclaré et sans facture."
        });
        Assert.Equal(InsuranceDecisionStatus.AConfirmer, jewelry.Statut);
        Assert.Null(jewelry.MontantEstimeEur);
        Assert.Contains("A08", jewelry.Clauses);

        var unknownFormula = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.Unknown,
            ClaimedAmountEur = 1500m,
            Circumstances = "Dégât des eaux dans la cuisine."
        });
        Assert.Equal(InsuranceDecisionStatus.AConfirmer, unknownFormula.Statut);
        Assert.Null(unknownFormula.MontantEstimeEur);
        Assert.Contains("A01", unknownFormula.Clauses);
    }

    [Fact]
    public void A02_EventBeforeEffectiveDate_RefusedImmediately()
    {
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S028",
            Product = InsuranceProduct.Auto,
            Formula = InsuranceFormula.AutoPremium,
            EventBeforeEffectiveDate = true,
            ClaimedAmountEur = 1800m,
            Circumstances = "Collision matérielle survenue avant la prise d'effet du contrat."
        });

        Assert.Equal(InsuranceDecisionStatus.NonPrisEnCharge, decision.Statut);
        Assert.Contains("A02", decision.Clauses);
    }

    [Fact]
    public void AuditJson_ContainsRequiredOperationalSchemaFields()
    {
        var preset = JulienAssurancesCorpus.Presets.First(p => p.Id == "S031");
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = preset.DossierId,
            Product = preset.Product,
            Formula = preset.Formula,
            ClaimedAmountEur = preset.ClaimedAmountEur,
            Circumstances = preset.CircumstancesFr
        });

        string json = decision.ToAuditJson();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("JA-OPS-2026-V1", root.GetProperty("referentiel").GetString());
        Assert.Equal("JA-2026-S031", root.GetProperty("dossier_id").GetString());
        Assert.Equal("PRIS_EN_CHARGE_EN_PRINCIPE", root.GetProperty("statut").GetString());
        Assert.Equal(2120m, root.GetProperty("montant_estime_eur").GetDecimal());
        Assert.Equal(180m, root.GetProperty("franchise_eur").GetDecimal());
        Assert.True(root.GetProperty("validation_humaine_requise").GetBoolean());
    }

    [Fact]
    public void S031_WaterAlreadyShutOff_DoesNotTriggerActiveLeakUrgency()
    {
        var preset = JulienAssurancesCorpus.Presets.First(p => p.Id == "S031");
        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = preset.DossierId,
            Product = preset.Product,
            Formula = preset.Formula,
            ClaimedAmountEur = preset.ClaimedAmountEur,
            Circumstances = preset.CircumstancesFr
        });

        Assert.Null(decision.ConsigneUrgenceSecurite);
        Assert.DoesNotContain("D07", decision.Clauses);
    }

    [Fact]
    public void PhotoCoherenceCheck_GlassPhotoOnWaterDamageClaim_FlagsInconsistencyAndEscalates()
    {
        var glassPhoto = new DamagePhotoInfo
        {
            FilePath = "baie_vitree_brisee.jpg",
            FileName = "baie_vitree_brisee.jpg",
            Domain = "HABITATION",
            PhotoCategory = "HOME_GLASS",
            Title = "Habitation : Baie vitrée fissurée",
            Description = "Double vitrage fissuré",
            InspectionReportFr = "Baie vitrée fissurée",
            InspectionReportEn = "Cracked glass door",
            IsCustomUpload = false
        };

        var decision = InsuranceRulesEngine.Evaluate(new InsuranceClaimInput
        {
            DossierId = "S031",
            Product = InsuranceProduct.Habitation,
            Formula = InsuranceFormula.HabEssentielle,
            ClaimedAmountEur = 2300m,
            Circumstances = "Fuite soudaine canalisation intérieure sous l'évier ayant endommagé le parquet.",
            AttachedPhoto = glassPhoto
        });

        Assert.Equal(InsuranceDecisionStatus.AConfirmer, decision.Statut);
        Assert.True(decision.EscaladeRequise);
        Assert.Null(decision.MontantEstimeEur);
        Assert.Contains("D08", decision.Clauses);
        Assert.Contains("Incohérence", decision.MotifEscalade ?? string.Empty);
    }

    [Fact]
    public void PromptBuilder_FrenchInstructionContainingWordEnglish_StillProducesPureFrenchPrompt()
    {
        string frInstruction = "The entire final answer must be written exclusively in French. The answer must not contain English.";
        string sys = InsurancePromptBuilder.BuildJulienAssurancesSystemPrompt(frInstruction, isEn: false);

        Assert.Contains("CONSIGNE DE LANGUE OBLIGATOIRE", sys);
        Assert.Contains("Verdict de Garantie", sys);
        Assert.DoesNotContain("Coverage Verdict", sys);
    }
}
