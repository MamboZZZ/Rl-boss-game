using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace ArenaRL
{
    public partial class AutoShot
    {
        // Use the live menu and its pointer handlers. The study runs only on request.
        IEnumerator InspectMenu(MatchManager match)
        {
            var ui = match.GetComponent<ArenaUI>();
            var root = ui.GetComponent<UIDocument>().rootVisualElement;
            bool ok = true;
            void Check(bool condition, string name)
            {
                if (condition) return;
                ok = false;
                Debug.LogError("[Inspection] " + name);
            }
            void Submit(string caption)
            {
                var button = root.Query<Button>().ToList().First(b => b.text == caption);
                using var click = NavigationSubmitEvent.GetPooled();
                click.target = button;
                button.SendEvent(click);
            }
            IEnumerator Drag(float x, float y)
            {
                var area = root.Q("Inspect fighter");
                Vector2 anchor = root.worldBound.center + Vector2.right * root.worldBound.width * .17f;
                Check(root.panel.Pick(anchor) == area,"Unable to pick preview");
                var mouse = new Event { type = EventType.MouseDown, button = 0, mousePosition = anchor, clickCount = 1 };
                using (var press = PointerDownEvent.GetPooled(mouse))
                {
                    press.target = area;
                    area.SendEvent(press);
                }
                yield return null;
                mouse.type = EventType.MouseDrag;
                mouse.mousePosition += new Vector2(x,y);
                using (var move = PointerMoveEvent.GetPooled(mouse))
                {
                    move.target = area;
                    area.SendEvent(move);
                }
                mouse.type = EventType.MouseUp;
                using (var release = PointerUpEvent.GetPooled(mouse))
                {
                    release.target = area;
                    area.SendEvent(release);
                }
                yield return null;
                Check(!area.HasPointerCapture(PointerId.mousePointerId),"Pointer was not released");
                Check(ui.Inspecting,"Drag did not turn preview");
            }
            for (int i=0;i<24;i++) yield return null;
            yield return Shot("menu");
            yield return Drag(-190, -42);
            Check(ui.InspectionAngles.x < -66f && ui.InspectionAngles.y < 0, "Wrong rotation");
            yield return Shot("profile");
            yield return Drag(-ui.InspectionAngles.x/.24f, -ui.InspectionAngles.y/.145f);
            yield return Shot("front");
            var face = root.Q("Inspect fighter");
            var m = new Event { type = EventType.ScrollWheel, mousePosition = face.worldBound.center, delta = new Vector2(0,-6f) };
            using (var wheel = WheelEvent.GetPooled(m))
            {
                wheel.target = face;
                face.SendEvent(wheel);
            }
            yield return null;
            Check(ui.InspectionZoom < .99f,"Zoom did not change");
            yield return Shot("zoom");
            m.type = EventType.MouseDown;
            m.button = 0;
            m.clickCount = 2;
            using (var reset = PointerDownEvent.GetPooled(m))
            {
                reset.target = face;
                face.SendEvent(reset);
            }
            Check(!ui.Inspecting && ui.InspectionZoom == 1f, "Reset failed");
            Submit("Red");
            yield return null;
            Check(ui.PreviewRed, "Team switch failed");
            yield return Drag(102, -138);
            yield return Shot("red");
            Submit("View outfit");
            yield return null;
            Check(!ui.ShowPortrait && !ui.Inspecting, "Outfit handoff failed");
            yield return Shot("outfit");
            yield return Drag(842, 31);
            yield return Shot("back");
            Submit("Portrait");
            yield return null;
            Check(ui.ShowPortrait && !ui.Inspecting && match.InMenu, "Inspection changed play state");
            Debug.Log("[Inspection] Review " + (ok ? "passed" : "FAILED"));
            Application.Quit(ok ? 0 : 2);
        }

        // -reviewStills <folder> -pictureStudy. Submit real UI Toolkit controls and
        // verify the preview, preset and cancellation paths without saving user prefs.
        IEnumerator PictureStudy(MatchManager match, CameraRig rig)
        {
            var ui = match.GetComponent<ArenaUI>();
            var root = ui.GetComponent<UIDocument>().rootVisualElement;
            bool ok = true;
            bool Visible(Button b)
            {
                for (VisualElement e = b; e != null; e = e.parent)
                    if (e.resolvedStyle.display == DisplayStyle.None) return false;
                return b.enabledInHierarchy;
            }
            void Check(bool value,string context)
            {
                if (value) return;
                Debug.LogError("[Picture] " + context);
                ok = false;
            }
            void Choose(string text,string row=null)
            {
                var target = (row==null ? root : root.Q<VisualElement>(row))?.Query<Button>().ToList().FirstOrDefault(b => b.text == text && Visible(b));
                Check(target!=null,"Missing control " + text);
                if (target==null) return;
                using var evt = NavigationSubmitEvent.GetPooled();
                evt.target = target;
                target.SendEvent(evt);
            }
            for (int i=0;i<26;i++) yield return null;
            var initial = ArenaPresentation.Current;
            Check(initial.PresetIndex==2,"Expected default Cinematic");
            Choose("Graphics");
            for (int i=0;i<9;i++) yield return null;
            Check(ui.Preview==0,"Missing portrait preview");
            yield return Shot("settings");
            void Layout()
            {
                var panel = root.Q<VisualElement>(className:"picture");
                var card = panel.worldBound;
                var area = root.worldBound;
                Check(card.yMin>=area.yMin-1 && card.yMax<=area.yMax+1 && card.xMax<=area.xMax+1,"Panel bounds "+card+" vs "+area);
                foreach(var btn in panel.Query<Button>().ToList())
                    if(Visible(btn)) Check(card.Contains(btn.worldBound.center) && btn.worldBound.height>=14,"Clipped control "+btn.text);
            }
            Layout();
            Choose("Materials & atmosphere");
            for (int i=0;i<6;i++) yield return null;
            Layout();
            yield return Shot("materials");
            Choose("Soft","Skin scattering");
            Choose("Simple","Fur shading");
            Choose("Sparse","Ground cover");
            Choose("Off","Wind");
            Choose("Off","Bloom");
            Choose("Off","Portrait focus");
            Choose("Medium","Volumetric fog");
            for (int i=0;i<5;i++) yield return null;
            var tune=ArenaPresentation.Current;
            Check(tune.skin==1 && tune.pelt==0 && tune.plants==0 && tune.wind==0 && tune.glow==0 && tune.lens==0 && tune.air==1,"Material controls");
            Choose("Image & shadows");
            Choose("Half","Texture detail");
            Choose("Off","Anti-aliasing");
            Choose("1024","Shadow atlas");
            Choose("22 m","Shadow distance");
            Choose("Off","Contact shadows");
            Choose("Off","Wet reflections");
            Choose("Off","Ambient occlusion");
            for (int i=0;i<5;i++) yield return null;
            tune=ArenaPresentation.Current;
            var pipeline=UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Check(tune.textures==0 && tune.antialias==0 && tune.shadows==0 && tune.reach==0 && tune.contact==0 &&
                tune.reflection==0 && tune.occlusion==0 && QualitySettings.globalTextureMipmapLimit==1 && pipeline &&
                pipeline.msaaSampleCount==1 && pipeline.mainLightShadowmapResolution==1024 && pipeline.shadowDistance==22,"Image controls");
            Choose("Cinematic");
            for (int i=0;i<8;i++) yield return null;
            Check(ArenaPresentation.Current.Equals(initial) && QualitySettings.globalTextureMipmapLimit==0 &&
                pipeline.msaaSampleCount==4 && pipeline.mainLightShadowmapResolution==4096 && pipeline.shadowDistance==46,"Restore preset");
            Choose("Arena");
            for (int i=0;i<8;i++) yield return null;
            Check(ui.Preview==2,"Missing arena preview");
            yield return Shot("cinematic");
            Choose("Light");
            for (int i=0;i<8;i++) yield return null;
            Check(ArenaPresentation.Current.PresetIndex==0,"Light");
            yield return Shot("light");
            Choose("High");
            for (int i=0;i<8;i++) yield return null;
            Check(ArenaPresentation.Current.PresetIndex==1,"High");
            yield return Shot("high");
            Choose("133%");
            for (int i=0;i<7;i++) yield return null;
            Check(ArenaPresentation.Current.resolution==2 && ArenaPresentation.Current.PresetIndex==-1,"Scale");
            yield return Shot("custom");
            Choose("Cancel");
            for (int i=0;i<6;i++) yield return null;
            Check(ui.Preview==-1 && initial.Equals(ArenaPresentation.Current),"Cancel did not restore previous settings");
            Choose("Graphics");
            for (int i=0;i<6;i++) yield return null;
            Choose("Outfit");
            for (int i=0;i<8;i++) yield return null;
            Check(ui.Preview==1,"Outfit");
            yield return Shot("outfit");
            Choose("High");
            for (int i=0;i<7;i++) yield return null;
            Choose("APPLY");
            for (int i=0;i<7;i++) yield return null;
            Check(ui.Preview==-1 && ArenaPresentation.Current.PresetIndex==1,"Apply");
            ui.Presentation?.Apply(initial);
            Check(match.InMenu, "Preview should not begin a match");
            // Compare surface shading in a stationary close-up under identical light.
            var still = new WaitForEndOfFrame();
            var portraitTime = Time.timeScale;
            ui.enabled = false;
            Time.timeScale = 0;
            rig.enabled = false;
            root.style.visibility = Visibility.Hidden;
            var look=initial;
            // Remove URP's cycling blue-noise sequence from the isolated comparisons.
            look.occlusion=0;
            ui.Presentation.Apply(look);
            for (int i=0;i<4;i++) yield return still;
            yield return Shot("diffusion");
            look.skin=1;
            ui.Presentation.Apply(look);
            for (int i=0;i<3;i++) yield return still;
            yield return Shot("wrap");
            look.skin=0;
            ui.Presentation.Apply(look);
            for (int i=0;i<3;i++) yield return still;
            yield return Shot("matte");
            ui.Presentation.Apply(initial);
            Time.timeScale=portraitTime;
            rig.enabled=true;
            ui.enabled=true;
            root.style.visibility=Visibility.Visible;
            Stage(match,4.7f,false,24);
            rig.Follow(0,CameraView.ThirdPerson);
            for(int i=0;i<28;i++) yield return null;
            // Same camera, simulation time and character pose on both sides.
            ui.enabled = false;
            Time.timeScale = 0;
            rig.enabled = false;
            root.style.visibility = Visibility.Hidden;
            var fixedLight=initial;
            fixedLight.occlusion=0;
            ui.Presentation.Apply(fixedLight);
            for(int i=0;i<4;i++) yield return still;
            yield return Shot("effects");
            var current = fixedLight;
            current.air = 0;
            ui.Presentation?.Apply(current);
            for (int i=0;i<3;i++) yield return still;
            yield return Shot("no-air");
            current = fixedLight;
            current.reflection = 0;
            ui.Presentation?.Apply(current);
            for (int i=0;i<3;i++) yield return still;
            yield return Shot("no-reflection");
            current = fixedLight;
            current.contact = 0;
            ui.Presentation.Apply(current);
            for (int i=0;i<3;i++) yield return still;
            yield return Shot("no-contact");
            ui.Presentation?.Apply(initial);
            Debug.Log("[Picture] Review " + (ok ? "passed" : "FAILED"));
            for (int i=0;i<6;i++) yield return null;
            Application.Quit(ok ? 0 : 2);
        }
    }
}
