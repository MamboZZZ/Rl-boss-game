using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ArenaRL
{
    public partial class ArenaUI
    {
        internal ArenaPresentation Presentation { get; set; }
        VisualElement graphicsLayer;
        bool graphicsOpen;
        int preview, graphicsPage;
        Picture before;
        internal int Preview => graphicsOpen && match.InMenu ? preview : -1;

        internal void OpenGraphics()
        {
            if (Presentation == null || graphicsOpen) return;
            before = ArenaPresentation.Current;
            graphicsOpen = true;
            preview = ShowPortrait ? 0 : 1;
            graphicsPage = 0;
            graphicsLayer ??= Layer("layer menu-overlay");
            Show(menuLayer,false);
            Show(pauseLayer,false);
            Show(hud,false);
            Show(graphicsLayer,true);
            BuildGraphics();
        }

        internal void CloseGraphics(bool apply)
        {
            if (!graphicsOpen) return;
            graphicsOpen = false;
            if (apply) Presentation.Save();
            else Presentation.Apply(before);
            Show(graphicsLayer,false);
            BlurFocus();
        }

        void BuildGraphics()
        {
            graphicsLayer.Clear();
            var card = new VisualElement();
            card.AddToClassList("card");
            card.AddToClassList("picture");
            graphicsLayer.Add(card);
            var state = ArenaPresentation.Current;
            card.Add(Text("GRAPHICS","picture-title"));
            card.Add(Text("Preview changes live.  Esc cancels.","picture-tip"));

            void Refresh()
            {
                Presentation.Apply(state);
                BuildGraphics();
            }
            var group = new VisualElement();
            var hint = Text("Move over a setting to see how it changes the picture.","picture-hint");
            void Row(string label, int active, string[] choices, Action<int> update, string description)
            {
                var row = new VisualElement();
                row.name = label;
                row.AddToClassList("picture-row");
                row.RegisterCallback<PointerEnterEvent>(_ => hint.text = description);
                row.RegisterCallback<FocusInEvent>(_ => hint.text = description);
                row.Add(Text(label,"picture-label"));
                row.Add(Segmented(choices,active,i => { update(i); Refresh(); }));
                group.Add(row);
            }
            var toggle = new[] { "Off", "On" };
            if (match.InMenu)
            {
                card.Add(Text("PREVIEW","section"));
                card.Add(Segmented(new[] { "Portrait", "Outfit", "Arena" },preview,i => {
                    preview = i;
                    BuildGraphics();
                }));
            }
            card.Add(Text(state.PresetIndex < 0 ? "QUALITY    /    CUSTOM" : "QUALITY","section"));
            card.Add(Segmented(new[] { "Light", "High", "Cinematic" },state.PresetIndex,i => {
                state = Picture.Preset(i);
                Refresh();
            }));
            card.Add(Text("FINE TUNING","section"));
            card.Add(Segmented(new[] { "Image & shadows", "Materials & atmosphere" },graphicsPage,i => {
                graphicsPage = i;
                BuildGraphics();
            }));
            group.AddToClassList("picture-group");
            card.Add(group);
            if (graphicsPage == 0)
            {
                Row("Render scale",state.resolution,new[] { "100%", "115%", "133%" },i => state.resolution=i,
                    "Above 100%, the scene renders extra pixels to refine fine details.");
                Row("Texture detail",state.textures,new[] { "Half", "Full" },i => state.textures=i,
                    "Full keeps the finest mip level. Changing this may briefly pause rendering.");
                Row("Anti-aliasing",state.antialias,new[] { "Off", "2x", "4x" },i => state.antialias=i,
                    "MSAA smooths blade edges and fine hair. More samples use more memory.");
                Row("Shadow atlas",state.shadows,new[] { "1024", "2048", "4096" },i => state.shadows=i,
                    "Higher resolution keeps more leaf and equipment detail in sunlight.");
                Row("Shadow distance",state.reach,new[] { "22 m", "34 m", "46 m" },i => state.reach=i,
                    "Sets how far from the camera the sun casts detailed shadows.");
                Row("Contact shadows",state.contact,new[] { "Off", "Short", "Fine" },i => state.contact=i,
                    "Traces fine shadows close to feet, armour and other visible surfaces.");
                Row("Ambient occlusion",state.occlusion,toggle,i => state.occlusion=i,
                    "Adds local shade in folds and creases where indirect light is blocked.");
                Row("Wet reflections",state.reflection,toggle,i => state.reflection=i,
                    "Puddles reflect nearby objects that are visible on screen.");
            }
            else
            {
                Row("Skin scattering",state.skin,new[] { "Off", "Soft", "Diffusion" },i => state.skin=i,
                    "Soft wraps light on skin. Diffusion also spreads colour in close views.");
                Row("Fur shading",state.pelt,new[] { "Simple", "Fine" },i => state.pelt=i,
                    "Fine adds highlights and backlighting along the guard hairs.");
                Row("Ground cover",state.plants,new[] { "Sparse", "Medium", "Dense" },i => state.plants=i,
                    "Controls grass, fallen leaves and fern density beyond the rope.");
                Row("Wind",state.wind,toggle,i => state.wind=i,
                    "Animates undergrowth and the cloth banners on both approaches.");
                Row("Volumetric fog",state.air,new[] { "Off", "Medium", "High" },i => state.air=i,
                    "Light scatters through the canopy. High samples smaller gaps between leaves.");
                Row("Bloom",state.glow,toggle,i => state.glow=i,
                    "Spreads highlights from lanterns, sparks and the sword.");
                Row("Portrait focus",state.lens,toggle,i => state.lens=i,
                    "Softens the background when viewing the face and outfit in the menu.");
            }
            card.Add(hint);
            card.Add(Button("APPLY", "primary", () => CloseGraphics(true)));
            card.Add(Button("Cancel","ghost", () => CloseGraphics(false)));
        }
    }
}
