using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ArenaRL
{
    // Draw repeated scans with GPU instancing. The original arena contains all
    // boundaries and collision. These instances never create GameObjects or contacts.
    internal sealed class WoodlandBorder : MonoBehaviour
    {
        struct Group
        {
            internal Mesh mesh;
            internal RenderParams parameters;
            internal Matrix4x4[] transforms;
            internal bool foliage;
        }
        readonly List<Group> groups = new List<Group>(12);
        readonly System.Random random = new System.Random(7328);
        float Next(float min=0,float max=1) => Mathf.Lerp(min,max,(float)random.NextDouble());

        internal void Create(MeshFilter[] shapes, Material[] surfaces)
        {
            if (shapes == null || surfaces == null || shapes.Length!=surfaces.Length) return;
            for (int i=0;i<shapes.Length;i++)
            {
                var filter=shapes[i];
                if (!filter) continue;
                var shape=filter.sharedMesh;
                var mat=surfaces[i];
                if (!shape || !mat) continue;
                bool fern=shape.name.StartsWith("Brake");
                bool rock=shape.name.StartsWith("Boulder");
                bool log=shape.name.StartsWith("Trunk");
                int count=fern ? 44 : rock ? 15 : log ? 19 : 21;
                var transforms=new List<Matrix4x4>(count);
                for (int j=0;j<count;j++)
                {
                    float a=(j+Next(-.29f,.29f))*(Mathf.PI*2/count)+2.4f*i;
                    float r=fern ? Next(9.24f,17.7f) : rock ? Next(10.2f,24.1f) : Next(11.27f,20f);
                    float x=Mathf.Cos(a)*r, z=Mathf.Sin(a)*r;
                    // Keep small air gaps around the two shrine approaches and eight stone lamps.
                    if (r<16 && Mathf.Abs(z)<1.45f) continue;
                    if (r<11.6f && Mathf.Abs(Mathf.Cos(a*4))<.36f) continue;
                    float t=Mathf.Max(0,r-15f);
                    float elevation=.045f*Mathf.Pow(t,1.25f)+.60f*Mathf.Sin(.13f*x)*Mathf.Cos(.11f*z)*Mathf.Min(1,t/10);
                    float multiplier=rock ? Next(.17f,.62f)*Mathf.SmoothStep(.81f,2.4f,(r-11)/9f) :
                        fern ? Next(.86f,2.16f) : Next(.83f,2.21f);
                    float sink=fern ? .028f : rock ? .093f : .064f;
                    var pos=new Vector3(x,elevation-sink*multiplier,z);
                    float tilt=fern ? 12f : rock ? 22f : 4f;
                    var rotation=Quaternion.Euler(Next(-tilt,tilt),Next(0,360),Next(-tilt,tilt));
                    var scale=new Vector3(1,Next(.79f,1.25f),Next(.82f,1.35f))*multiplier;
                    // The FBX unit/axis correction lives on the imported transform, outside the mesh.
                    transforms.Add(Matrix4x4.TRS(pos,rotation,scale)*filter.transform.localToWorldMatrix);
                }
                if (transforms.Count==0) continue;
                groups.Add(new Group {
                    mesh=shape, foliage=fern, transforms=transforms.ToArray(),
                    parameters=new RenderParams(mat) {
                        shadowCastingMode=fern ? ShadowCastingMode.Off : ShadowCastingMode.On,
                        receiveShadows=true, lightProbeUsage=LightProbeUsage.Off,
                        worldBounds=new Bounds(Vector3.up*1.5f,new Vector3(60,12,60))
                    }
                });
            }
        }

        void LateUpdate()
        {
            var density = ArenaPresentation.Current.plants;
            foreach (var g in groups)
            {
                int count=g.transforms.Length;
                if (g.foliage && density<2) count=Mathf.CeilToInt(count*(density==0 ? .24f : .65f));
                if (SystemInfo.supportsInstancing)
                    Graphics.RenderMeshInstanced(g.parameters,g.mesh,0,g.transforms,count);
                else
                    for (int j=0;j<count;j++) Graphics.RenderMesh(g.parameters,g.mesh,0,g.transforms[j]);
            }
        }
    }
}
