using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Windows.Media;

namespace StickyDesk.Models
{
    [DataContract]
    public sealed class NoteItem
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Content { get; set; }
        [DataMember] public string RichContent { get; set; }
        [DataMember] public double Left { get; set; }
        [DataMember] public double Top { get; set; }
        [DataMember] public double Width { get; set; }
        [DataMember] public double Height { get; set; }
        [DataMember] public string Theme { get; set; }
        [DataMember] public bool IsLocked { get; set; }
        [DataMember] public bool IsAlwaysOnTop { get; set; }
        [DataMember] public double Opacity { get; set; }
        [DataMember] public double FontSize { get; set; }
        [DataMember] public string CreatedUtc { get; set; }
        [DataMember] public string UpdatedUtc { get; set; }

        public NoteItem()
        {
            Id = Guid.NewGuid().ToString("N");
            Content = string.Empty;
            RichContent = string.Empty;
            Left = 120;
            Top = 120;
            Width = 280;
            Height = 250;
            Theme = "Yellow";
            IsLocked = false;
            IsAlwaysOnTop = false;
            Opacity = 0.96;
            FontSize = 14.5;
            string now = DateTime.UtcNow.ToString("o");
            CreatedUtc = now;
            UpdatedUtc = now;
        }
    }

    [DataContract]
    public sealed class AppState
    {
        [DataMember] public List<NoteItem> Notes { get; set; }
        [DataMember] public bool ClickThroughWhenLocked { get; set; }
        [DataMember] public string DefaultTheme { get; set; }
        [DataMember] public double DefaultOpacity { get; set; }
        [DataMember] public bool HotkeysEnabled { get; set; }
        [DataMember] public string UnlockPin { get; set; }

        public AppState()
        {
            Notes = new List<NoteItem>();
            ClickThroughWhenLocked = false;
            DefaultTheme = "Yellow";
            DefaultOpacity = 0.96;
            HotkeysEnabled = true;
            UnlockPin = string.Empty;
        }
    }

    public sealed class ThemePalette
    {
        public string Name { get; private set; }
        public SolidColorBrush BodyBrush { get; private set; }
        public SolidColorBrush HeaderBrush { get; private set; }
        public SolidColorBrush BorderBrush { get; private set; }
        public SolidColorBrush TextBrush { get; private set; }
        public SolidColorBrush MutedBrush { get; private set; }
        public SolidColorBrush SwatchBrush { get; private set; }
        public SolidColorBrush HoverBrush { get; private set; }

        private ThemePalette(
            string name,
            string bodyHex,
            string headerHex,
            string borderHex,
            string textHex,
            string mutedHex,
            string swatchHex,
            string hoverHex)
        {
            Name = name;
            BodyBrush = Freeze(bodyHex);
            HeaderBrush = Freeze(headerHex);
            BorderBrush = Freeze(borderHex);
            TextBrush = Freeze(textHex);
            MutedBrush = Freeze(mutedHex);
            SwatchBrush = Freeze(swatchHex);
            HoverBrush = Freeze(hoverHex);
        }

        private static SolidColorBrush Freeze(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static readonly IReadOnlyList<ThemePalette> All = new List<ThemePalette>
        {
            new ThemePalette("Yellow",   "#FFF6B3", "#FBE46D", "#E2C747", "#2B2204", "#786622", "#F5D033", "#18000000"),
            new ThemePalette("Green",    "#DCFCE7", "#B8F5CD", "#7FE3A4", "#0E2D1B", "#3A6E50", "#4ADE80", "#18000000"),
            new ThemePalette("Blue",     "#DBEAFE", "#BCDAFE", "#88BDFC", "#0F2442", "#3B5C8E", "#60A5FA", "#18000000"),
            new ThemePalette("Lavender", "#EDE9FE", "#DDD6FE", "#BFAEFD", "#25184D", "#5E4B8E", "#A78BFA", "#18000000"),
            new ThemePalette("Rose",     "#FFE4E6", "#FECDD3", "#FC9FA9", "#3D1219", "#8B3C48", "#FB7185", "#18000000"),
            new ThemePalette("Red",      "#DC2626", "#B91C1C", "#991B1B", "#FFFFFF", "#FECACA", "#DC2626", "#28FFFFFF"),
            new ThemePalette("Slate",    "#1E293B", "#0F172A", "#334155", "#F1F5F9", "#94A3B8", "#475569", "#28FFFFFF")
        };

        public static ThemePalette Get(string name)
        {
            for (int i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return All[i];
            }
            return All[0];
        }
    }
}
