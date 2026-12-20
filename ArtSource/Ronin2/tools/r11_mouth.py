"""Rest-space lip bindings and the portion of the upper dental arch visible in a breath."""
import numpy as np
from r8_mesh import V,ease,FACE

def split_lips(mesh,shape):
    """Resolve the opposing edges of the lip seam on the original face topology.
    Use distance along the mesh. At rest, upper and lower lip loops nearly touch.
    """
    import heapq
    vertices=np.asarray(mesh['vertices'])
    near=(abs(vertices[:,0])<.032)&(vertices[:,1]>.119)&(abs(vertices[:,2]-1.467)<.019)
    graph={i:{} for i in np.nonzero(near)[0]}
    for face in mesh['faces']:
        for a,b in zip(face,face[1:]+face[:1]):
            if a in graph and b in graph:
                graph[a][b]=graph[b][a]=float(np.linalg.norm(vertices[a]-vertices[b]))
    def distances(y,z):
        point=np.array([0,y,z])
        root=int(np.argmin(np.linalg.norm(vertices-point,axis=1)))
        assert np.linalg.norm(vertices[root]-point)<.0003
        result={root:0.}
        heap=[(0.,root)]
        while heap:
            d,u=heapq.heappop(heap)
            if d>result[u]:continue
            for v,length in graph[u].items():
                candidate=length+d
                if candidate<result.get(v,100.):
                    result[v]=candidate
                    heapq.heappush(heap,(candidate,v))
        return result
    upper=distances(.15262,1.46715)
    lower=distances(.15150,1.46680)
    for i in upper:
        x,y,z=vertices[i]
        influence=ease(.0183,.006,abs(x))*ease(.125,.142,y)*ease(.014,.005,abs(z-1.467))
        if influence<=0:continue
        base=shape.weights[i].get("chin",0.)
        split=ease(-.0014,.0014,upper[i]-lower[i])
        jaw=(1-influence)*base+influence*split
        # Bring the lips to a gentle contact at rest without flattening the bow.
        seal=ease(.024,.016,abs(x))*ease(.13,.142,y)
        shape.verts[i].z+=(split-.5)*.00064*seal*ease(.004,.001,abs(z-1.467))
        shape.weights[i]={'Head':1-jaw,'chin':jaw}


def arch(tails):
    # All surfaces use spare texels in the face atlas, below the neckline.
    rows=[]
    for h in (-.0057,0,.0057):
        rows.append([V((j*.0015,.0928-.0121*(j/16)**2-abs(h)*.17,
                        1.6584+h+.00069*(j/14)**2)) for j in range(-16,17)])
    tails.grid(rows,FACE,{'Head':.60,'chin':.40},flip=True,
               uv=lambda u,v:(.005+.003*u,.01+.006*v))
    # Round the incisal edge and keep the enamel well behind the inner lip.
    # Central incisors are slightly longer than the lateral incisors.
    for side in (-1,1):
        for i,(mid,width,tip) in enumerate(((4.1,8.12,1656.98),(11.39,6.38,1657.24),(17.27,5.7,1657.74))):
            tooth=[]
            for h,span,depth in ((0,.71,-1.35),(.12,.89,-.43),(.43,.984,-.11),
                                  (1.04,1,0),(3.9,.981,-.04),(6.5,.88,-.55)):
                line=[]
                for k in range(11):
                    u=k/5-1
                    x=side*mid+.5*width*span*u
                    y=98.15-.0172*x*x+depth-.43*u*u-.24*u**6
                    z=tip+h+.175*u*u-.115*u*side+(.16 if side>0 and i<1 else 0)
                    line.append(V((x*.001,y*.001,z*.001)))
                tooth.append(line)
            tails.grid(tooth,FACE,'Head',flip=True,uv=lambda u,v:(.020+.016*u,.004+.012*v))
