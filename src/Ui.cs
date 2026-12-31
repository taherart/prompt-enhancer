using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace PromptEnhancer
{
    /// <summary>Shared look and window helpers.</summary>
    internal static class Ui
    {
        public const string Sparkle = "M9,1 C9.7,6 12,8.3 17,9 C12,9.7 9.7,12 9,17 C8.3,12 6,9.7 1,9 C6,8.3 8.3,6 9,1 Z M17.5,13 C17.8,15.2 18.8,16.2 21,16.5 C18.8,16.8 17.8,17.8 17.5,20 C17.2,17.8 16.2,16.8 14,16.5 C16.2,16.2 17.2,15.2 17.5,13 Z";

        private const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <SolidColorBrush x:Key='Bg' Color='#1C1F24'/>
  <SolidColorBrush x:Key='Surface' Color='#272B32'/>
  <SolidColorBrush x:Key='Hover' Color='#343A43'/>
  <SolidColorBrush x:Key='Line' Color='#3D444E'/>
  <SolidColorBrush x:Key='Text' Color='#F1F3F5'/>
  <SolidColorBrush x:Key='Muted' Color='#A9B1BC'/>
  <SolidColorBrush x:Key='Accent' Color='#4CC9A4'/>
  <SolidColorBrush x:Key='AccentHover' Color='#6AD8B7'/>
  <SolidColorBrush x:Key='OnAccent' Color='#0E1F19'/>
  <SolidColorBrush x:Key='Error' Color='#FF9A8F'/>

  <Style x:Key='Focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate>
    <Rectangle Margin='-2' RadiusX='8' RadiusY='8' Stroke='#F1F3F5' StrokeThickness='1.5'/>
  </ControlTemplate></Setter.Value></Setter></Style>

  <Style TargetType='Button'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Background' Value='{StaticResource Surface}'/>
    <Setter Property='Padding' Value='14,7'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='B' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='{StaticResource Hover}'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key='Primary' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Foreground' Value='{StaticResource OnAccent}'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='B' Background='{StaticResource Accent}' CornerRadius='6' Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='{StaticResource AccentHover}'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key='Quiet' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Foreground' Value='{StaticResource Muted}'/>
    <Setter Property='Padding' Value='9,5'/>
  </Style>

  <Style TargetType='RadioButton'>
    <Setter Property='Foreground' Value='{StaticResource Muted}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
      <Border x:Name='B' Background='Transparent' CornerRadius='5' Padding='11,5'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='{StaticResource Text}'/></Trigger>
        <Trigger Property='IsChecked' Value='True'>
          <Setter TargetName='B' Property='Background' Value='{StaticResource Accent}'/>
          <Setter Property='Foreground' Value='{StaticResource OnAccent}'/>
        </Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style TargetType='CheckBox'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='VerticalContentAlignment' Value='Center'/>
    <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
  </Style>

  <Style x:Key='Field' TargetType='Control'>
    <Setter Property='Background' Value='{StaticResource Surface}'/>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='BorderBrush' Value='{StaticResource Line}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Padding' Value='8,6'/>
  </Style>

  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='10'/>
    <Setter Property='MinWidth' Value='10'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Track x:Name='PART_Track' IsDirectionReversed='True'>
        <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
          <Border Background='#59626F' CornerRadius='3' Margin='2'/>
        </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      </Track>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";

        private static ResourceDictionary styles;

        public static FrameworkElement Load(Window window, string xaml)
        {
            if (styles == null) styles = (ResourceDictionary)XamlReader.Parse(Styles);
            window.Resources.MergedDictionaries.Add(styles);
            window.FontFamily = new FontFamily("Segoe UI");
            window.FontSize = 13;
            TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
            // Styles are looked up at run time, so the markup uses DynamicResource.
            var root = (FrameworkElement)XamlReader.Parse("<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' " + xaml);
            window.Content = root;
            return root;
        }

        public static IntPtr Handle(Window w) { return new WindowInteropHelper(w).EnsureHandle(); }

        /// <summary>Places a shown window near a point, fully inside that monitor.</summary>
        public static void PlaceNear(Window w, Native.POINT pt)
        {
            IntPtr h = Handle(w);
            Native.RECT area = Native.WorkArea(pt);
            for (int pass = 0; pass < 2; pass++) // moving to a screen with another scale changes the size
            {
                Native.RECT r;
                Native.GetWindowRect(h, out r);
                int width = r.Right - r.Left, height = r.Bottom - r.Top;
                int x = Math.Max(area.Left, Math.Min(pt.X - width / 3, area.Right - width));
                int y = Math.Max(area.Top, Math.Min(pt.Y + 12, area.Bottom - height));
                Native.MoveTopmost(h, x, y);
            }
        }
    }
}
