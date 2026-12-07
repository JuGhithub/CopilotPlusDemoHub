using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace CopilotPlusDemoHub.Core;

public enum AppThemeMode
{
    Dark,
    Light
}

/// <summary>
/// Gestionnaire de thème global Clair / Sombre (Dark & Fluent Light) pour CopilotPlusDemoHub.
/// Met à jour les ressources dynamiques d'App.xaml ET adapte proprement les surfaces et textes
/// codés en dur dans les vues existantes tout en préservant la réversibilité exacte vers le thème Sombre.
/// </summary>
public static class ThemeManager
{
    public static AppThemeMode CurrentTheme { get; private set; } = AppThemeMode.Dark;

    public static event Action<AppThemeMode>? ThemeChanged;

    // Propriétés attachées pour mémoriser les pinceaux sombres d'origine et restaurer au pixel près
    private static readonly DependencyProperty OriginalBgProperty =
        DependencyProperty.RegisterAttached("OriginalBg", typeof(Brush), typeof(ThemeManager), new PropertyMetadata(null));

    private static readonly DependencyProperty OriginalFgProperty =
        DependencyProperty.RegisterAttached("OriginalFg", typeof(Brush), typeof(ThemeManager), new PropertyMetadata(null));

    private static readonly DependencyProperty OriginalBorderProperty =
        DependencyProperty.RegisterAttached("OriginalBorder", typeof(Brush), typeof(ThemeManager), new PropertyMetadata(null));

    private static readonly DependencyProperty HasCapturedOriginalsProperty =
        DependencyProperty.RegisterAttached("HasCapturedOriginals", typeof(bool), typeof(ThemeManager), new PropertyMetadata(false));

    private static readonly DependencyProperty ForcedLightOverrideProperty =
        DependencyProperty.RegisterAttached("ForcedLightOverride", typeof(bool), typeof(ThemeManager), new PropertyMetadata(false));

    public static void ToggleTheme()
    {
        ApplyTheme(CurrentTheme == AppThemeMode.Dark ? AppThemeMode.Light : AppThemeMode.Dark);
    }

    public static void ApplyTheme(AppThemeMode mode)
    {
        CurrentTheme = mode;

        if (Application.Current?.Resources is ResourceDictionary res)
        {
            if (mode == AppThemeMode.Light)
            {
                SetBrush(res, "BgDarkBrush", Color.FromRgb(0xF1, 0xF5, 0xF9));         // #F1F5F9 Slate 100
                SetBrush(res, "SidebarBgBrush", Color.FromRgb(0xFF, 0xFF, 0xFF));      // #FFFFFF Pure White
                SetBrush(res, "CardBgBrush", Color.FromRgb(0xFF, 0xFF, 0xFF));         // #FFFFFF White Card
                SetBrush(res, "CardBgHoverBrush", Color.FromRgb(0xF1, 0xF5, 0xF9));    // #F1F5F9 Subtle hover
                SetBrush(res, "CardBorderBrush", Color.FromRgb(0xCB, 0xD5, 0xE1));     // #CBD5E1 Slate 300
                SetBrush(res, "InputBgBrush", Color.FromRgb(0xF8, 0xFA, 0xFC));        // #F8FAFC Slate 50

                SetBrush(res, "TextPrimaryBrush", Color.FromRgb(0x0F, 0x17, 0x2A));    // #0F172A Slate 900
                SetBrush(res, "TextSecondaryBrush", Color.FromRgb(0x47, 0x55, 0x69));  // #475569 Slate 600
                SetBrush(res, "TextMutedBrush", Color.FromRgb(0x64, 0x74, 0x8B));      // #64748B Slate 500

                SetBrush(res, "CopilotBlueBrush", Color.FromRgb(0x02, 0x84, 0xC7));    // #0284C7
                SetBrush(res, "CopilotCyanBrush", Color.FromRgb(0x03, 0x69, 0xA1));    // #0369A1 (high contrast on white)
                SetBrush(res, "NpuGreenBrush", Color.FromRgb(0x05, 0x96, 0x69));       // #059669 Emerald 600
                SetBrush(res, "GpuAmberBrush", Color.FromRgb(0xD9, 0x77, 0x06));       // #D97706 Amber 600
                SetBrush(res, "DangerRedBrush", Color.FromRgb(0xDC, 0x26, 0x26));      // #DC2626 Red 600
                SetBrush(res, "CpuIndigoBrush", Color.FromRgb(0x4F, 0x46, 0xE5));      // #4F46E5 Indigo 600

                SetBrush(res, "DropdownBgBrush", Color.FromRgb(0xFF, 0xFF, 0xFF));
                SetBrush(res, "ScrollThumbBrush", Color.FromRgb(0xCB, 0xD5, 0xE1));
                SetBrush(res, "CatalogCardBgBrush", Color.FromRgb(0xFF, 0xFF, 0xFF));
                SetBrush(res, "CatalogCardHoverBgBrush", Color.FromRgb(0xE0, 0xF2, 0xFE));
                SetBrush(res, "CatalogCardBorderBrush", Color.FromRgb(0xCB, 0xD5, 0xE1));
                SetBrush(res, "PillBgBrush", Color.FromRgb(0xFF, 0xFF, 0xFF));
                SetBrush(res, "NavActiveBgBrush", Color.FromRgb(0xE0, 0xF2, 0xFE));
                SetBrush(res, "NavHoverBgBrush", Color.FromRgb(0xF1, 0xF5, 0xF9));
                SetBrush(res, "IconBadgeBgBrush", Color.FromRgb(0xE0, 0xF2, 0xFE));       // #E0F2FE Sky 100
                SetBrush(res, "IconBadgeBorderBrush", Color.FromRgb(0xBA, 0xE6, 0xFD));   // #BAE6FD Sky 200
                SetBrush(res, "TagPillBgBrush", Color.FromRgb(0xF0, 0xF9, 0xFF));         // #F0F9FF Sky 50
                SetBrush(res, "TagPillBorderBrush", Color.FromRgb(0xBA, 0xE6, 0xFD));     // #BAE6FD Sky 200
                SetBrush(res, "TagPillFgBrush", Color.FromRgb(0x03, 0x69, 0xA1));         // #0369A1 Sky 700
                SetBrush(res, "AccentBadgeBgBrush", Color.FromRgb(0xE0, 0xF2, 0xFE));     // #E0F2FE Sky 100
                SetBrush(res, "AccentBadgeFgBrush", Color.FromRgb(0x03, 0x69, 0xA1));     // #0369A1 Sky 700
                SetBrush(res, "SuccessBadgeBgBrush", Color.FromRgb(0xDC, 0xFC, 0xE7));    // #DCFCE7 Green 100
                SetBrush(res, "SuccessBadgeFgBrush", Color.FromRgb(0x04, 0x78, 0x57));    // #047857 Emerald 700
                SetBrush(res, "SubtleSurfaceBrush", Color.FromRgb(0xF8, 0xFA, 0xFC));     // #F8FAFC Slate 50
            }
            else
            {
                SetBrush(res, "BgDarkBrush", Color.FromRgb(0x0B, 0x0F, 0x19));
                SetBrush(res, "SidebarBgBrush", Color.FromRgb(0x0F, 0x17, 0x2A));
                SetBrush(res, "CardBgBrush", Color.FromRgb(0x1E, 0x29, 0x3B));
                SetBrush(res, "CardBgHoverBrush", Color.FromRgb(0x28, 0x35, 0x4E));
                SetBrush(res, "CardBorderBrush", Color.FromRgb(0x33, 0x41, 0x55));
                SetBrush(res, "InputBgBrush", Color.FromRgb(0x0F, 0x17, 0x2A));

                SetBrush(res, "TextPrimaryBrush", Color.FromRgb(0xF8, 0xFA, 0xFC));
                SetBrush(res, "TextSecondaryBrush", Color.FromRgb(0x94, 0xA3, 0xB8));
                SetBrush(res, "TextMutedBrush", Color.FromRgb(0x64, 0x74, 0x8B));

                SetBrush(res, "CopilotBlueBrush", Color.FromRgb(0x02, 0x84, 0xC7));
                SetBrush(res, "CopilotCyanBrush", Color.FromRgb(0x38, 0xBD, 0xF8));
                SetBrush(res, "NpuGreenBrush", Color.FromRgb(0x10, 0xB9, 0x81));
                SetBrush(res, "GpuAmberBrush", Color.FromRgb(0xF5, 0x9E, 0x0B));
                SetBrush(res, "DangerRedBrush", Color.FromRgb(0xEF, 0x44, 0x44));
                SetBrush(res, "CpuIndigoBrush", Color.FromRgb(0x63, 0x66, 0xF1));

                SetBrush(res, "DropdownBgBrush", Color.FromRgb(0x0C, 0x14, 0x24));
                SetBrush(res, "ScrollThumbBrush", Color.FromRgb(0x33, 0x41, 0x55));
                SetBrush(res, "CatalogCardBgBrush", Color.FromRgb(0x11, 0x1B, 0x2E));
                SetBrush(res, "CatalogCardHoverBgBrush", Color.FromRgb(0x17, 0x26, 0x40));
                SetBrush(res, "CatalogCardBorderBrush", Color.FromRgb(0x24, 0x34, 0x4D));
                SetBrush(res, "PillBgBrush", Color.FromRgb(0x1E, 0x29, 0x3B));
                SetBrush(res, "NavActiveBgBrush", Color.FromRgb(0x1E, 0x29, 0x3B));
                SetBrush(res, "NavHoverBgBrush", Color.FromRgb(0x1A, 0x24, 0x3D));
                SetBrush(res, "IconBadgeBgBrush", Color.FromRgb(0x16, 0x25, 0x40));
                SetBrush(res, "IconBadgeBorderBrush", Color.FromRgb(0x2A, 0x3E, 0x5E));
                SetBrush(res, "TagPillBgBrush", Color.FromRgb(0x0A, 0x12, 0x21));
                SetBrush(res, "TagPillBorderBrush", Color.FromRgb(0x23, 0x33, 0x4D));
                SetBrush(res, "TagPillFgBrush", Color.FromRgb(0x7D, 0xD3, 0xFC));
                SetBrush(res, "AccentBadgeBgBrush", Color.FromRgb(0x0C, 0x4A, 0x6E));
                SetBrush(res, "AccentBadgeFgBrush", Color.FromRgb(0xBA, 0xE6, 0xFD));
                SetBrush(res, "SuccessBadgeBgBrush", Color.FromRgb(0x06, 0x4E, 0x3B));
                SetBrush(res, "SuccessBadgeFgBrush", Color.FromRgb(0x34, 0xD3, 0x99));
                SetBrush(res, "SubtleSurfaceBrush", Color.FromRgb(0x0F, 0x17, 0x2A));
            }
        }

        // Adapter toutes les fenêtres ouvertes
        if (Application.Current?.Windows != null)
        {
            foreach (Window win in Application.Current.Windows)
            {
                ApplyToElementTree(win, mode);
            }
        }

        ThemeChanged?.Invoke(mode);
    }

    /// <summary>
    /// Applique le thème courant à une vue ou fenêtre nouvellement chargée (ex: changement de démo dans ViewContainer).
    /// </summary>
    public static void ApplyCurrentThemeTo(DependencyObject? root)
    {
        if (root == null) return;
        ApplyToElementTree(root, CurrentTheme);
    }

    private static void SetBrush(ResourceDictionary res, string key, Color color)
    {
        res[key] = new SolidColorBrush(color);
    }

    private static void ApplyToElementTree(DependencyObject root, AppThemeMode mode, bool insideColoredAccent = false)
    {
        if (root == null) return;

        bool currentIsAccent = insideColoredAccent;

        if (root is FrameworkElement fe)
        {
            currentIsAccent = AdaptElement(fe, mode, insideColoredAccent);
        }

        // Parcourir l'arbre logique (couvre aussi les enfants collapsed / ScrollViewer / ContentControl)
        var visited = new HashSet<DependencyObject>();
        foreach (object childObj in LogicalTreeHelper.GetChildren(root))
        {
            if (childObj is DependencyObject child && visited.Add(child))
            {
                ApplyToElementTree(child, mode, currentIsAccent);
            }
        }

        // Parcourir aussi l'arbre visuel (pour les ItemsControl générés / DataTemplates)
        if (root is Visual || root is System.Windows.Media.Media3D.Visual3D)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child != null && visited.Add(child))
                {
                    ApplyToElementTree(child, mode, currentIsAccent);
                }
            }
        }
    }

    private static bool AdaptElement(FrameworkElement fe, AppThemeMode mode, bool insideColoredAccent)
    {
        // Capturer une seule fois les pinceaux locaux (uniquement ceux explicitement posés sur l'élément, pas hérités de Style)
        if (!(bool)fe.GetValue(HasCapturedOriginalsProperty))
        {
            fe.SetValue(HasCapturedOriginalsProperty, true);

            if (fe is Border b && b.ReadLocalValue(Border.BackgroundProperty) != DependencyProperty.UnsetValue)
                fe.SetValue(OriginalBgProperty, b.Background);
            else if (fe is Control c && c.ReadLocalValue(Control.BackgroundProperty) != DependencyProperty.UnsetValue)
                fe.SetValue(OriginalBgProperty, c.Background);
            else if (fe is Panel p && p.ReadLocalValue(Panel.BackgroundProperty) != DependencyProperty.UnsetValue)
                fe.SetValue(OriginalBgProperty, p.Background);

            if (fe is Border bb && bb.ReadLocalValue(Border.BorderBrushProperty) != DependencyProperty.UnsetValue)
                fe.SetValue(OriginalBorderProperty, bb.BorderBrush);
            else if (fe is Control cb && cb.ReadLocalValue(Control.BorderBrushProperty) != DependencyProperty.UnsetValue)
                fe.SetValue(OriginalBorderProperty, cb.BorderBrush);

            if (fe is TextBlock tb && tb.ReadLocalValue(TextBlock.ForegroundProperty) != DependencyProperty.UnsetValue)
                fe.SetValue(OriginalFgProperty, tb.Foreground);
            else if (fe is Control cf && cf.ReadLocalValue(Control.ForegroundProperty) != DependencyProperty.UnsetValue)
                fe.SetValue(OriginalFgProperty, cf.Foreground);
        }

        var origBg = fe.GetValue(OriginalBgProperty) as Brush;
        var origBorder = fe.GetValue(OriginalBorderProperty) as Brush;
        var origFg = fe.GetValue(OriginalFgProperty) as Brush;

        // Détecter si cet élément est un bouton/badge fortement coloré (bleu/vert/rouge/ambre vif)
        // où le texte blanc DOIT rester blanc même en mode Clair !
        bool selfIsVividAccent = IsVividAccentButtonOrBadge(fe, origBg);
        bool effectiveInsideAccent = insideColoredAccent || selfIsVividAccent;

        if (mode == AppThemeMode.Dark)
        {
            // Restaurer les pinceaux d'origine exacts
            if (origBg != null) SetLocalBg(fe, origBg);
            if (origBorder != null) SetLocalBorder(fe, origBorder);
            if (origFg != null) SetLocalFg(fe, origFg);

            if ((bool)fe.GetValue(ForcedLightOverrideProperty))
            {
                fe.SetValue(ForcedLightOverrideProperty, false);
                if (origFg == null && fe is Control cfReset)
                    cfReset.ClearValue(Control.ForegroundProperty);
                if (origBorder == null && fe is Button btnReset)
                {
                    btnReset.ClearValue(Control.BorderBrushProperty);
                    btnReset.ClearValue(Control.BorderThicknessProperty);
                }
            }
            return effectiveInsideAccent;
        }

        // MODE CLAIR : remapper uniquement les surfaces sombres neutres & textes blancs hors badges vifs
        bool remappedBgToLight = false;
        if (origBg != null && !selfIsVividAccent)
        {
            var mappedBg = MapDarkBgToLight(origBg);
            if (mappedBg != null)
            {
                SetLocalBg(fe, mappedBg);
                remappedBgToLight = true;
            }
        }

        if (origBorder != null && !selfIsVividAccent)
        {
            var mappedBorder = MapDarkBorderToLight(origBorder);
            if (mappedBorder != null)
            {
                SetLocalBorder(fe, mappedBorder);
            }
        }

        if (origFg != null && !effectiveInsideAccent)
        {
            var mappedFg = MapDarkFgToLight(origFg);
            if (mappedFg != null)
            {
                SetLocalFg(fe, mappedFg);
            }
        }
        else if (origFg == null && remappedBgToLight && !effectiveInsideAccent && fe is Control ctrl)
        {
            // Fix crucial : les boutons utilisant ModernButtonStyle (Foreground="White" via Style)
            // avec un Background sombre surchargé (ex: #1E293B -> remappé #E2E8F0) gardaient un texte blanc illisible !
            var effectiveFg = ctrl.Foreground;
            if (effectiveFg != null && MapDarkFgToLight(effectiveFg) != null)
            {
                ctrl.Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));
                fe.SetValue(ForcedLightOverrideProperty, true);
            }

            if (origBorder == null && ctrl is Button btnLight)
            {
                btnLight.BorderBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
                btnLight.BorderThickness = new Thickness(1);
                fe.SetValue(ForcedLightOverrideProperty, true);
            }
        }

        return effectiveInsideAccent;
    }

    private static bool IsVividAccentButtonOrBadge(FrameworkElement fe, Brush? origBg)
    {
        if (fe is Button btn)
        {
            // Les boutons avec ModernButtonStyle sans override sombre ont un fond bleu vif (#0284C7) -> texte blanc !
            if (origBg == null && btn.Style != null)
            {
                var modernStyle = Application.Current?.TryFindResource("ModernButtonStyle") as Style;
                if (ReferenceEquals(btn.Style, modernStyle)) return true;
            }
        }

        if (origBg is SolidColorBrush scb)
        {
            Color c = scb.Color;
            if (c.A < 200) return false;
            // Bleu vif (#0284C7), Vert vif (#10B981, #064E3B), Rouge vif (#EF4444, #450A0A), Ambre (#F59E0B, #451A03), Indigo (#312E81, #4F46E5)
            int max = Math.Max(c.R, Math.Max(c.G, c.B));
            int min = Math.Min(c.R, Math.Min(c.G, c.B));
            int chroma = max - min;

            // Les surfaces sombres neutres bleu-gris (#0B0F19, #0F172A, #1E293B, #162032, #0F243E, #132238) ont un chroma modéré et sont remappées en clair.
            // Les vrais badges/boutons colorés (bleu saturé #0284C7, vert #064E3B/#10B981, rouge #450A0A/#EF4444, ambre #451A03/#F59E0B, indigo #312E81) restent colorés !
            if (c.R == 0x02 && c.G == 0x84 && c.B == 0xC7) return true; // CopilotBlue
            if (c.R == 0x06 && c.G == 0x4E && c.B == 0x3B) return true; // Emerald dark badge
            if (c.R == 0x0C && c.G == 0x4A && c.B == 0x6E) return true; // Cyan dark active pill
            if (c.R == 0x45 && c.G == 0x0A && c.B == 0x0A) return true; // Red badge
            if (c.R == 0x45 && c.G == 0x1A && c.B == 0x03) return true; // Amber badge
            if (c.R == 0x31 && c.G == 0x2E && c.B == 0x81) return true; // Indigo badge
            if (c.R == 0x1E && c.G == 0x3A && c.B == 0x8A) return true; // Deep blue icon badge
            if (chroma > 85) return true;
        }

        return false;
    }

    private static Brush? MapDarkBgToLight(Brush orig)
    {
        if (orig is LinearGradientBrush)
        {
            // Remapper les bannières hero sombres (ex: WelcomeView) vers un dégradé clair élégant
            var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(0xE0, 0xF2, 0xFE), 0.0));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(0xF8, 0xFA, 0xFC), 0.6));
            grad.GradientStops.Add(new GradientStop(Color.FromRgb(0xEC, 0xFD, 0xF5), 1.0));
            return grad;
        }

        if (orig is not SolidColorBrush scb) return null;
        Color c = scb.Color;
        if (c.A == 0) return null; // Transparent

        // Backdrop semi-transparent (#99040812) -> voile plus léger (ne pas toucher aux micro-badges #22000000)
        if (c.A >= 120 && c.A < 230 && c.R < 30 && c.G < 30 && c.B < 40)
            return new SolidColorBrush(Color.FromArgb(0x55, 0x0F, 0x17, 0x2A));
        if (c.A < 120) return null;

        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        if (luminance > 0.35) return null; // Déjà clair

        // Très sombre (#020617, #09101E, #0A101E, #0B0F19, #0B1324) -> gris très clair #F1F5F9
        if (luminance < 0.09)
            return new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9));

        // Sombre intermédiaire (#0F172A, #0F192E, #111B2E, #131E33, #132238) -> Blanc pur #FFFFFF
        if (luminance < 0.14)
            return new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));

        // Carte / pill sombre (#162032, #1A253A, #1E293B, #172554) -> Bleu-gris très doux #E2E8F0
        return new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0));
    }

    private static Brush? MapDarkBorderToLight(Brush orig)
    {
        if (orig is not SolidColorBrush scb) return null;
        Color c = scb.Color;
        if (c.A == 0) return null;

        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        int chroma = Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));

        // Bordures sombres discrètes (#1E293B, #26354D, #334155, #475569) -> #CBD5E1
        if (luminance < 0.42 && chroma < 60)
        {
            return new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
        }

        return null;
    }

    private static Brush? MapDarkFgToLight(Brush orig)
    {
        if (orig is not SolidColorBrush scb) return null;
        Color c = scb.Color;

        double luminance = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
        if (luminance < 0.55) return null; // Déjà suffisamment foncé pour être lisible sur blanc

        int chroma = Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));

        // Blanc / gris clair (#FFFFFF, #F8FAFC, #E2E8F0, #CBD5E1) -> Slate 900 (#0F172A)
        if (chroma < 35)
        {
            return luminance > 0.85
                ? new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A))
                : new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55));
        }

        // Cyan clair (#38BDF8, #7DD3FC, #BAE6FD) -> Bleu profond (#0369A1)
        if (c.B > c.R && c.G > c.R)
            return new SolidColorBrush(Color.FromRgb(0x03, 0x69, 0xA1));

        // Vert clair (#34D399, #6EE7B7, #A7F3D0) -> Vert émeraude foncé (#047857)
        if (c.G >= c.R && c.G >= c.B)
            return new SolidColorBrush(Color.FromRgb(0x04, 0x78, 0x57));

        // Rouge/rose clair (#FCA5A5) -> Rouge foncé (#B91C1C)
        if (c.R > c.G && c.R > c.B && c.G < 185)
            return new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C));

        // Ambre/jaune clair (#FBBF24, #FDE68A) -> Ambre foncé (#B45309)
        if (c.R > 200 && c.G > 160 && c.B < 160)
            return new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09));

        // Indigo/lavande clair (#A5B4FC, #E0E7FF) -> Indigo foncé (#4338CA)
        if (c.B > 200)
            return new SolidColorBrush(Color.FromRgb(0x43, 0x38, 0xCA));

        return new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A));
    }

    private static void SetLocalBg(FrameworkElement fe, Brush brush)
    {
        if (fe is Border b) b.Background = brush;
        else if (fe is Control c) c.Background = brush;
        else if (fe is Panel p) p.Background = brush;
    }

    private static void SetLocalBorder(FrameworkElement fe, Brush brush)
    {
        if (fe is Border b) b.BorderBrush = brush;
        else if (fe is Control c) c.BorderBrush = brush;
    }

    private static void SetLocalFg(FrameworkElement fe, Brush brush)
    {
        if (fe is TextBlock tb) tb.Foreground = brush;
        else if (fe is Control c) c.Foreground = brush;
    }
}
