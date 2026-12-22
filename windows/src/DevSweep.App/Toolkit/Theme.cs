using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace DevSweep.App.Toolkit;

/// <summary>
/// DevSweep's styles. Every colour is a Fluent theme resource (ThemeResource), so light,
/// dark and high contrast all come from Windows; the dictionary is parsed once at start-up
/// (there is no XAML compiler step), and the smoke test proves it parses.
/// </summary>
internal static class Theme
{
    private const string Xaml = """
        <ResourceDictionary
            xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <ResourceDictionary.ThemeDictionaries>
            <ResourceDictionary x:Key="Light">
              <Thickness x:Key="DsBadgeBorderThickness">0</Thickness>
              <Thickness x:Key="DsSelectedBorderThickness">0</Thickness>
              <Thickness x:Key="DsHoverBorderThickness">0</Thickness>
              <x:Double x:Key="DsElevationZ">24</x:Double>
              <SolidColorBrush x:Key="DsSelectedBorderBrush" Color="{ThemeResource SystemAccentColor}" />
              <SolidColorBrush x:Key="DsNavSelectedFill" Color="{ThemeResource SystemAccentColorDark1}" />
              <SolidColorBrush x:Key="DsNavSelectedText" Color="#FFFFFFFF" />
            </ResourceDictionary>
            <ResourceDictionary x:Key="Dark">
              <Thickness x:Key="DsBadgeBorderThickness">0</Thickness>
              <Thickness x:Key="DsSelectedBorderThickness">0</Thickness>
              <Thickness x:Key="DsHoverBorderThickness">0</Thickness>
              <x:Double x:Key="DsElevationZ">24</x:Double>
              <SolidColorBrush x:Key="DsSelectedBorderBrush" Color="{ThemeResource SystemAccentColor}" />
              <SolidColorBrush x:Key="DsNavSelectedFill" Color="{ThemeResource SystemAccentColorLight2}" />
              <SolidColorBrush x:Key="DsNavSelectedText" Color="#FF000000" />
            </ResourceDictionary>
            <ResourceDictionary x:Key="HighContrast">
              <Thickness x:Key="DsBadgeBorderThickness">1</Thickness>
              <Thickness x:Key="DsSelectedBorderThickness">2</Thickness>
              <Thickness x:Key="DsHoverBorderThickness">1</Thickness>
              <x:Double x:Key="DsElevationZ">0</x:Double>
              <SolidColorBrush x:Key="DsSelectedBorderBrush" Color="{ThemeResource SystemColorHighlightColor}" />
              <SolidColorBrush x:Key="DsNavSelectedFill" Color="{ThemeResource SystemColorHighlightColor}" />
              <SolidColorBrush x:Key="DsNavSelectedText" Color="{ThemeResource SystemColorHighlightTextColor}" />
            </ResourceDictionary>
          </ResourceDictionary.ThemeDictionaries>

          <!-- Tokens. Spacing 4/8/12/16/24/32 (Tokens.Space*), radii, type ramp, strokes. -->
          <x:Double x:Key="DsSpace1">4</x:Double>
          <x:Double x:Key="DsSpace2">8</x:Double>
          <x:Double x:Key="DsSpace3">12</x:Double>
          <x:Double x:Key="DsSpace4">16</x:Double>
          <x:Double x:Key="DsSpace6">24</x:Double>
          <x:Double x:Key="DsSpace8">32</x:Double>
          <CornerRadius x:Key="DsRadiusSmall">4</CornerRadius>
          <CornerRadius x:Key="DsRadiusMedium">8</CornerRadius>
          <CornerRadius x:Key="DsRadiusLarge">12</CornerRadius>
          <FontFamily x:Key="DsFontDisplay">Segoe UI Variable Display</FontFamily>
          <FontFamily x:Key="DsFontText">Segoe UI Variable Text</FontFamily>

          <Style x:Key="DsRoot" TargetType="Grid">
            <Setter Property="Background" Value="{ThemeResource SolidBackgroundFillColorBaseBrush}" />
          </Style>
          <Style x:Key="DsDisplay" TargetType="TextBlock">
            <Setter Property="FontFamily" Value="Segoe UI Variable Display" />
            <Setter Property="FontSize" Value="44" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsDisplayAccent" TargetType="TextBlock">
            <Setter Property="FontFamily" Value="Segoe UI Variable Display" />
            <Setter Property="FontSize" Value="44" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource AccentTextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsTitle" TargetType="TextBlock">
            <Setter Property="FontFamily" Value="Segoe UI Variable Display" />
            <Setter Property="FontSize" Value="28" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsSubtitle" TargetType="TextBlock">
            <Setter Property="FontFamily" Value="Segoe UI Variable Display" />
            <Setter Property="FontSize" Value="20" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsBig" TargetType="TextBlock">
            <Setter Property="FontFamily" Value="Segoe UI Variable Display" />
            <Setter Property="FontSize" Value="34" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsBigAccent" TargetType="TextBlock">
            <Setter Property="FontFamily" Value="Segoe UI Variable Display" />
            <Setter Property="FontSize" Value="34" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource AccentTextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsStrong" TargetType="TextBlock">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsBody" TargetType="TextBlock">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsSecondary" TargetType="TextBlock">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorSecondaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsCaption" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorSecondaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsSectionHeading" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorSecondaryBrush}" />
          </Style>
          <Style x:Key="DsAccentText" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource AccentTextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsWarningText" TargetType="TextBlock">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorCautionBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsCriticalText" TargetType="TextBlock">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorCriticalBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsMono" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="FontFamily" Value="Cascadia Mono, Consolas" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
            <Setter Property="IsTextSelectionEnabled" Value="True" />
          </Style>
          <Style x:Key="DsCard" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource CardBackgroundFillColorDefaultBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource CardStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="16" />
          </Style>
          <Style x:Key="DsCodeBox" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource CardStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="10" />
          </Style>
          <Style x:Key="DsSelectedRow" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource DsSelectedBorderBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsSelectedBorderThickness}" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="12,8" />
          </Style>
          <Style x:Key="DsRow" TargetType="Border">
            <Setter Property="Background" Value="Transparent" />
            <Setter Property="BorderBrush" Value="Transparent" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="12,8" />
          </Style>
          <!-- The sidebar (P8): rows, the accent row and its sliding highlight, sub-rows with their quiet fill. -->
          <Style x:Key="DsNavRow" TargetType="Border">
            <Setter Property="Background" Value="Transparent" />
            <Setter Property="BorderBrush" Value="Transparent" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="10,0" />
          </Style>
          <Style x:Key="DsNavRowHover" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="10,0" />
          </Style>
          <Style x:Key="DsNavRowPressed" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorTertiaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="10,0" />
          </Style>
          <Style x:Key="DsNavRowSelected" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource DsNavSelectedFill}" />
            <Setter Property="BorderBrush" Value="{ThemeResource DsNavSelectedFill}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="10,0" />
          </Style>
          <Style x:Key="DsNavSubRow" TargetType="Border">
            <Setter Property="Background" Value="Transparent" />
            <Setter Property="BorderBrush" Value="Transparent" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="5" />
            <Setter Property="Padding" Value="10,0" />
          </Style>
          <Style x:Key="DsNavSubRowHover" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="5" />
            <Setter Property="Padding" Value="10,0" />
          </Style>
          <Style x:Key="DsNavSubRowPressed" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorTertiaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="5" />
            <Setter Property="Padding" Value="10,0" />
          </Style>
          <Style x:Key="DsNavSubRowSelected" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource DsSelectedBorderBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="5" />
            <Setter Property="Padding" Value="10,0" />
          </Style>
          <Style x:Key="DsNavHighlight" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource DsNavSelectedFill}" />
            <Setter Property="CornerRadius" Value="6" />
          </Style>
          <Style x:Key="DsNavSubHighlight" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="CornerRadius" Value="5" />
          </Style>
          <Style x:Key="DsNavTitle" TargetType="TextBlock">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsNavTitleSelected" TargetType="TextBlock">
            <Setter Property="FontSize" Value="14" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource DsNavSelectedText}" />
          </Style>
          <Style x:Key="DsNavSubTitle" TargetType="TextBlock">
            <Setter Property="FontSize" Value="13" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsNavSubTitleSelected" TargetType="TextBlock">
            <Setter Property="FontSize" Value="13" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsNavBadge" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorSecondaryBrush}" />
          </Style>
          <Style x:Key="DsNavBadgeSelected" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource DsNavSelectedText}" />
          </Style>
          <Style x:Key="DsNavIcon" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsNavIconSelected" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource DsNavSelectedText}" />
          </Style>
          <Style x:Key="DsSidebarDocked" TargetType="Border">
            <Setter Property="Background" Value="Transparent" />
            <Setter Property="BorderThickness" Value="0" />
          </Style>
          <Style x:Key="DsSidebarOverlay" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SolidBackgroundFillColorBaseBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource SurfaceStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="0,0,1,0" />
          </Style>
          <Style x:Key="DsPageSurface" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource LayerFillColorDefaultBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource CardStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1,1,0,0" />
            <Setter Property="CornerRadius" Value="8,0,0,0" />
          </Style>
          <Style x:Key="DsRowHover" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="12,8" />
          </Style>
          <Style x:Key="DsRowPressed" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorTertiaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsHoverBorderThickness}" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="12,8" />
          </Style>
          <Style x:Key="DsAccentBar" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource AccentFillColorDefaultBrush}" />
            <Setter Property="Width" Value="3" />
            <Setter Property="Height" Value="16" />
            <Setter Property="CornerRadius" Value="2" />
            <Setter Property="HorizontalAlignment" Value="Left" />
            <Setter Property="VerticalAlignment" Value="Center" />
          </Style>
          <Style x:Key="DsBetaPill" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource AccentFillColorDefaultBrush}" />
            <Setter Property="CornerRadius" Value="9" />
            <Setter Property="Padding" Value="8,1,8,2" />
            <Setter Property="VerticalAlignment" Value="Center" />
          </Style>
          <Style x:Key="DsBetaPillText" TargetType="TextBlock">
            <Setter Property="FontSize" Value="11" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Foreground" Value="{ThemeResource TextOnAccentFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsSegmentTrack" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="2" />
          </Style>
          <Style x:Key="DsDivider" TargetType="Border">
            <Setter Property="Height" Value="1" />
            <Setter Property="Background" Value="{ThemeResource DividerStrokeColorDefaultBrush}" />
          </Style>
          <Style x:Key="DsFooterBar" TargetType="Border">
            <Setter Property="BorderBrush" Value="{ThemeResource DividerStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="0,1,0,0" />
            <Setter Property="Padding" Value="24,14,24,14" />
          </Style>
          <Style x:Key="DsInspector" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SolidBackgroundFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource CardStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1,0,0,0" />
          </Style>
          <Style x:Key="DsScrim" TargetType="Grid">
            <Setter Property="Background" Value="{ThemeResource SmokeFillColorDefaultBrush}" />
          </Style>
          <Style x:Key="DsSheet" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SolidBackgroundFillColorBaseBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource SurfaceStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
          </Style>
          <Style x:Key="DsBarTrack" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource ControlStrongFillColorDisabledBrush}" />
            <Setter Property="CornerRadius" Value="6" />
          </Style>
          <Style x:Key="DsBarUsed" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource ControlStrongFillColorDefaultBrush}" />
          </Style>
          <Style x:Key="DsBarCleanable" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource AccentFillColorDefaultBrush}" />
          </Style>
          <Style x:Key="DsBetter" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SystemFillColorAttentionBackgroundBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource AccentFillColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsBadgeBorderThickness}" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="12" />
          </Style>
          <Style x:Key="DsIconSuccess" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorSuccessBrush}" />
          </Style>
          <Style x:Key="DsIconCaution" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorCautionBrush}" />
          </Style>
          <Style x:Key="DsIconCritical" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorCriticalBrush}" />
          </Style>
          <Style x:Key="DsIconSecondary" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorSecondaryBrush}" />
          </Style>
          <Style x:Key="DsIconTertiary" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorTertiaryBrush}" />
          </Style>
          <Style x:Key="DsIconAccent" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource AccentFillColorDefaultBrush}" />
          </Style>
          <Style x:Key="DsIconPrimary" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsDotGood" TargetType="Border">
            <Setter Property="Width" Value="8" />
            <Setter Property="Height" Value="8" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="VerticalAlignment" Value="Center" />
            <Setter Property="Background" Value="{ThemeResource SystemFillColorSuccessBrush}" />
          </Style>
          <Style x:Key="DsDotCaution" TargetType="Border">
            <Setter Property="Width" Value="8" />
            <Setter Property="Height" Value="8" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="VerticalAlignment" Value="Center" />
            <Setter Property="Background" Value="{ThemeResource SystemFillColorCautionBrush}" />
          </Style>
          <Style x:Key="DsDotCritical" TargetType="Border">
            <Setter Property="Width" Value="8" />
            <Setter Property="Height" Value="8" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="VerticalAlignment" Value="Center" />
            <Setter Property="Background" Value="{ThemeResource SystemFillColorCriticalBrush}" />
          </Style>
          <Style x:Key="DsDotNeutral" TargetType="Border">
            <Setter Property="Width" Value="8" />
            <Setter Property="Height" Value="8" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="VerticalAlignment" Value="Center" />
            <Setter Property="Background" Value="{ThemeResource TextFillColorTertiaryBrush}" />
          </Style>
          <Style x:Key="DsCaptionCaution" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorCautionBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsCaptionPrimary" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorPrimaryBrush}" />
            <Setter Property="TextWrapping" Value="Wrap" />
          </Style>
          <Style x:Key="DsIconAccentText" TargetType="FontIcon">
            <Setter Property="Foreground" Value="{ThemeResource AccentTextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsChoice" TargetType="Border">
            <Setter Property="Background" Value="Transparent" />
            <Setter Property="BorderBrush" Value="{ThemeResource ControlStrongStrokeColorDefaultBrush}" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="10,8" />
          </Style>
          <Style x:Key="DsChoiceSelected" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SubtleFillColorSecondaryBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource DsSelectedBorderBrush}" />
            <Setter Property="BorderThickness" Value="2" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="9,7" />
          </Style>
          <Style x:Key="DsSuccessBox" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SystemFillColorSuccessBackgroundBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource SystemFillColorSuccessBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsBadgeBorderThickness}" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="12,8" />
          </Style>
          <Style x:Key="DsWarningBox" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SystemFillColorCautionBackgroundBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource SystemFillColorCautionBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsBadgeBorderThickness}" />
            <Setter Property="CornerRadius" Value="8" />
            <Setter Property="Padding" Value="12,8" />
          </Style>

          <Style x:Key="DsBadgeNeutral" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SystemFillColorNeutralBackgroundBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource TextFillColorSecondaryBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsBadgeBorderThickness}" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="Padding" Value="6,1" />
          </Style>
          <Style x:Key="DsBadgeAccent" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SystemFillColorAttentionBackgroundBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource AccentTextFillColorPrimaryBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsBadgeBorderThickness}" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="Padding" Value="6,1" />
          </Style>
          <Style x:Key="DsBadgeGood" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SystemFillColorSuccessBackgroundBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource SystemFillColorSuccessBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsBadgeBorderThickness}" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="Padding" Value="6,1" />
          </Style>
          <Style x:Key="DsBadgeCaution" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SystemFillColorCautionBackgroundBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource SystemFillColorCautionBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsBadgeBorderThickness}" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="Padding" Value="6,1" />
          </Style>
          <Style x:Key="DsBadgeCritical" TargetType="Border">
            <Setter Property="Background" Value="{ThemeResource SystemFillColorCriticalBackgroundBrush}" />
            <Setter Property="BorderBrush" Value="{ThemeResource SystemFillColorCriticalBrush}" />
            <Setter Property="BorderThickness" Value="{ThemeResource DsBadgeBorderThickness}" />
            <Setter Property="CornerRadius" Value="4" />
            <Setter Property="Padding" Value="6,1" />
          </Style>
          <Style x:Key="DsBadgeTextNeutral" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource TextFillColorSecondaryBrush}" />
          </Style>
          <Style x:Key="DsBadgeTextAccent" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource AccentTextFillColorPrimaryBrush}" />
          </Style>
          <Style x:Key="DsBadgeTextGood" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorSuccessBrush}" />
          </Style>
          <Style x:Key="DsBadgeTextCaution" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorCautionBrush}" />
          </Style>
          <Style x:Key="DsBadgeTextCritical" TargetType="TextBlock">
            <Setter Property="FontSize" Value="12" />
            <Setter Property="Foreground" Value="{ThemeResource SystemFillColorCriticalBrush}" />
          </Style>
        </ResourceDictionary>
        """;

    private const string Namespaces = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

    private static readonly Dictionary<string, Style> Styles = new(StringComparer.Ordinal);

    /// <summary>
    /// Merges the dictionary (so the theme dictionaries resolve) and parses every style on its own
    /// for the C# views: a value read back out of a ResourceDictionary does not come back as a typed
    /// <see cref="Style"/> under Native AOT, while the object XamlReader returns does.
    /// </summary>
    public static void Load(Application app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(Xaml));
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(Xaml, "<Style x:Key=\"(?<key>[^\"]+)\"(?<rest>.*?)</Style>", System.Text.RegularExpressions.RegexOptions.Singleline))
        {
            string text = $"<Style {Namespaces}{match.Groups["rest"].Value}</Style>";
            Styles[match.Groups["key"].Value] = (Style)XamlReader.Load(text);
        }

        if (!Styles.ContainsKey("DsBody"))
        {
            throw new InvalidOperationException("DevSweep's styles did not load.");
        }
    }

    public static Style Style(string key)
        => Styles.TryGetValue(key, out Style? style) ? style : throw new InvalidOperationException($"Style {key} is missing.");

    /// <summary>A button whose text is the critical colour (Remove), resolved by ThemeResource so it follows light, dark and high contrast.</summary>
    public static Button DangerButton()
        => (Button)XamlReader.Load($"<Button {Namespaces} Foreground=\"{{ThemeResource SystemFillColorCriticalBrush}}\" />");

    /// <summary>A button with the Fluent accent style (resolved by ThemeResource when it enters the tree).</summary>
    public static Button AccentButton()
        => (Button)XamlReader.Load($"<Button {Namespaces} Style=\"{{ThemeResource AccentButtonStyle}}\" />");
}
