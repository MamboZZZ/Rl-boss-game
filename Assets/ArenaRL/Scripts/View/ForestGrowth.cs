using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ArenaRL
{
    // A single view-only mesh for the ground cover. All positions use the existing
    // flat annulus, outside the strikeable area. No physics or gameplay RNG calls.
    internal sealed class ForestGrowth
    {
        readonly System.Random rng = new System.Random(91217);
        readonly List<Vector3> verts = new List<Vector3>(174000);
        readonly List<Color32> tints = new List<Color32>(174000);
        readonly List<Vector2> uv = new List<Vector2>(174000);
        readonly List<int> indices = new List<int>(282000);
        Color start, tip;
        float threshold;
        float Next(float a=0f, float b=1f) => a+(b-a)*(float)rng.NextDouble();
        static Vector3 Radial(float a) => new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
        static readonly Vector3 Up = Vector3.up;

        void Add(Vector3 p, float t, float wind, float edge)
        {
            verts.Add(p);
            var c = Color.Lerp(start,tip,t);
            c.a = threshold;
            tints.Add(c);
            uv.Add(new Vector2(edge,wind));
        }

        void Tri(int a, int b, int c)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        // Five vertices per bent blade, opening at different angles inside a tuft.
        void Tuft(Vector3 root, float size, float warmth)
        {
            threshold = Next(.01f,.99f);
            start = new Color(.084f,.103f,.066f);
            tip = Color.Lerp(new Color(.27f,.42f,.21f),new Color(.677f,.602f,.281f),warmth);
            tip *= Next(.73f,1.24f);
            float yaw = Next(0,6.28f);
            for (int j=0; j<13; j++)
            {
                int i = verts.Count;
                Vector3 d = Radial(yaw + j*2.39996f);
                Vector3 side = Vector3.Cross(Up,d);
                Vector3 pos = root + d*Next(.01f,.118f) + side*Next(-.047f,.047f);
                float length = size*Next(.54f,1.31f);
                Vector3 width = side*Next(.0048f,.0157f);
                float reach = Next(.25f,1.04f);
                Vector3 mid = pos + length*(.62f*Up+d*(reach*.36f));
                Vector3 end = pos + length*(Up*(1.07f-reach*.29f)+d*reach+side*Next(-.42f,.26f));
                Add(pos-width,0,0,-1);
                Add(pos+width,0,0,1);
                Add(mid-width*.64f,.54f,length*.34f,-1);
                Add(mid+width*.64f,.61f,length*.36f,1);
                Add(end,1,length,0);
                Tri(i,i+1,i+2);
                Tri(i+1,i+3,i+2);
                Tri(i+2,i+3,i+4);
            }
        }

        // Each frond has a bowed rachis with individually folded leaflets.
        void Fern(Vector3 root, float size, float lime)
        {
            threshold = Next(.005f,.77f);
            start = new Color(.054f,.109f,.068f);
            tip = Color.Lerp(new Color(.237f,.457f,.261f),new Color(.525f,.636f,.263f),lime)*Next(.71f,1.11f);
            float yaw = Next(0,6.28f);
            for (int k=0; k<8; k++)
            {
                Vector3 outwards = Radial(yaw + k*2.4f);
                Vector3 side = Vector3.Cross(Up,outwards);
                float length = size*Next(.67f,1.12f);
                float arch = Next(.38f,.93f);
                Vector3 Spine(float t) => root + length*(outwards*t + Up*(t*(arch+1.13f)-1.28f*t*t));
                Vector3 last = root;
                for (int n=1;n<=9;n++)
                {
                    float t=n/9f;
                    Vector3 p = Spine(t);
                    Vector3 width = side*length*.009f;
                    int i=verts.Count;
                    Add(last-width,t*.75f,(t-.11f)*size*.61f,-1);
                    Add(last+width,t*.78f,(t-.11f)*size*.61f,1);
                    Add(p-width,t*.81f,t*size*.61f,-1);
                    Add(p+width,t*.85f,t*size*.61f,1);
                    Tri(i,i+1,i+2);
                    Tri(i+1,i+3,i+2);
                    if(n>1)
                    {
                        for(int sign=-1; sign<=1; sign+=2)
                        {
                            float scale = length*(.033f+.172f*Mathf.Sin(2.97f*t))*Next(.79f,1.02f);
                            Vector3 axis = (side*sign + outwards*(.43f+.73f*t))*scale;
                            Vector3 ridge = p+axis*.43f+Up*.12f*scale;
                            Vector3 wide = (p-last).normalized*scale*.197f;
                            float sway=t*size*.61f;
                            int q=verts.Count;
                            Add(p,t*.53f,sway,0);
                            Add(ridge-wide,t*.76f+.092f,sway+.014f,-1);
                            Add(ridge+Up*scale*.06f,t*.77f+.12f,sway+.014f,0);
                            Add(ridge+wide,t*.75f+.115f,sway+.014f,1);
                            Add(p+axis-Up*scale*Next(.14f,.55f),t*.61f+.39f,sway+.046f,0);
                            Tri(q,q+1,q+2);
                            Tri(q,q+2,q+3);
                            Tri(q+1,q+4,q+2);
                            Tri(q+2,q+4,q+3);
                        }
                    }
                    last=p;
                }
            }
        }

        // Dry leaves on the ground: two in three a pointed oval folded along its rib, the others a maple with seven
        // lobes. Both have a stalk and a rim that curls off the soil. Shapes and colours are (proposed).
        static readonly float[] Oval = { .16f,.255f, .38f,.37f, .61f,.31f, .82f,.165f };    // place along the rib, half width
        static readonly float[] Lobes = { -138,.46f, -94,.76f, -47,.94f, 0,1, 47,.94f, 94,.76f, 138,.46f };   // angle, length
        void Leaf(Vector3 p, float a, float radius)
        {
            threshold=Next(.01f,.86f);
            Vector3 d = Radial(a);
            Vector3 side = Vector3.Cross(d,Up);
            bool maple = Next()<.34f;
            start = maple ? Color.Lerp(new Color(.37f,.12f,.085f),new Color(.49f,.245f,.13f),Next())
                : Color.Lerp(new Color(.36f,.26f,.175f),new Color(.52f,.42f,.285f),Next());
            tip = (maple ? Color.Lerp(new Color(.61f,.19f,.125f),new Color(.73f,.385f,.2f),Next())
                : Color.Lerp(new Color(.55f,.375f,.23f),new Color(.71f,.59f,.39f),Next()))*Next(.6f,1.05f);
            float fold = Next(.06f,.42f), curl = Next(.02f,.3f), size = radius*(maple ? 1.06f : 2.05f);
            int hub = verts.Count;
            if (maple)
            {
                Vector3 At(float angle, float reach, float lift)
                {
                    var way = Quaternion.AngleAxis(angle,Up)*d;
                    return p+way*(reach*size)+Up*(size*(lift+curl*reach*reach));
                }
                Add(p,.2f,0,0);
                Add(At(-172,.13f,0),.3f,0,-1);
                for (int k=0; k<Lobes.Length; k+=2)
                {
                    float turn = Lobes[k]+Next(-5,5), reach = Lobes[k+1]*Next(.88f,1.08f);
                    float next = k+2<Lobes.Length ? (Lobes[k]+Lobes[k+2])*.5f : 172;
                    Add(At(turn-10.5f,reach*.6f,fold*.2f),.7f,0,-1);
                    Add(At(turn,reach,0),1,0,0);
                    Add(At(turn+10.5f,reach*.6f,fold*.2f),.7f,0,1);
                    Add(At(next,k+2<Lobes.Length ? .3f*Mathf.Min(reach,.9f) : .13f,0),.42f,0,1);
                }
                for (int k=hub+1; k+1<verts.Count; k++) Tri(hub,k,k+1);
            }
            else
            {
                Vector3 At(float along, float across) => p+d*((along-.5f)*size)+side*(across*size)
                    +Up*(size*(Mathf.Abs(across)*fold+curl*(along-.4f)*(along-.4f)));
                Add(At(0,0),.1f,0,0);
                for (int k=0; k<Oval.Length; k+=2)
                {
                    float uneven = Next(.88f,1.09f);
                    Add(At(Oval[k],-Oval[k+1]*uneven),.68f,0,-1);
                    Add(At(Oval[k]+.03f,0),.34f,0,0);
                    Add(At(Oval[k],Oval[k+1]*(1.97f-uneven)),.76f,0,1);
                }
                Add(At(1,0),1,0,0);
                Tri(hub,hub+1,hub+2); Tri(hub,hub+2,hub+3);
                for (int k=hub+1; k+3<verts.Count-1; k+=3)
                {
                    Tri(k,k+3,k+4); Tri(k,k+4,k+1);
                    Tri(k+1,k+4,k+5); Tri(k+1,k+5,k+2);
                }
                int end = verts.Count-1;
                Tri(end-3,end,end-2); Tri(end-2,end,end-1);
            }
            // The stalk continues the rib backwards and bends to one side.
            int stem = verts.Count;
            var root = maple ? p : p-d*(.5f*size);
            Add(root-side*(size*.016f),.1f,0,0);
            Add(root+side*(size*.016f),.1f,0,0);
            Add(root-d*(size*Next(.3f,.52f))+side*(size*Next(-.13f,.13f))+Up*(size*.05f),.3f,0,0);
            Tri(stem,stem+1,stem+2);
        }

        internal Mesh Plant(Material material, Transform parent)
        {
            for (int i=0; i<1380; i++)
            {
                float a=Next(0,Mathf.PI*2);
                float r=8.48f+Mathf.Pow(Next(),1.64f)*6.19f;
                float patch=.5f+.5f*Mathf.Sin(11*a+1.75f*r)*Mathf.Sin(29*a);
                float h=Next(.171f,.52f)*(.39f+.87f*patch)*Mathf.SmoothStep(.44f,1,(r-8.42f)*.87f);
                Tuft(Radial(a)*r-Up*.019f,h,Next(.04f,.76f)*patch);
            }
            for (int i=0; i<107; i++)
            {
                float a=Next(0,Mathf.PI*2);
                float r=Next(9.33f,14.05f);
                Fern(Radial(a)*r-Up*.027f,Next(.29f,.97f)*Mathf.SmoothStep(.52f,1,(r-9)*.45f),Next());
            }
            for (int i=0; i<1030; i++)
            {
                float a=Next(0,Mathf.PI*2);
                float r=8.4f-Mathf.Pow(Next(),4.5f)*8.1f;
                Leaf(Radial(a)*r+Up*Next(.002f,.008f),Next(0,Mathf.PI*2),Next(.019f,.063f));
            }
            var mesh = new Mesh { name="Cedars / margin",indexFormat=IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0,uv);
            mesh.SetColors(tints);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            mesh.bounds=new Bounds(Vector3.up,new Vector3(33,4,33));
            mesh.UploadMeshData(true);
            var growth=new GameObject("Forest floor / view only");
            growth.transform.SetParent(parent,false);
            growth.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=growth.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            return mesh;
        }
    }
}
