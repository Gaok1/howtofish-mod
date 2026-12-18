// Rasterizador das prévias para Blender sem EGL. Coordenadas em metros,
// atributos de textura e sombra corrigidos pela perspectiva.
#include <algorithm>
#include <cmath>
#include <vector>

using namespace std;
struct Vertex {float x,y,z,s,t,d,u,v;};
struct Color {float r,g,b;};

static constexpr int S = 1536;
template<bool shadow>
void paint(int w,int h, int n, const Vertex* pts, const Color* cols,
           float *depth, float *light, const unsigned char *atlas, unsigned char *rgb){
    for(int i=0;i<n;i++){
        const Vertex a=pts[3*i], b=pts[3*i+1], c=pts[3*i+2];
        float ax=shadow?a.s:a.x, ay=shadow?a.t:a.y;
        float bx=shadow?b.s:b.x, by=shadow?b.t:b.y;
        float cx=shadow?c.s:c.x, cy=shadow?c.t:c.y;
        float area=(bx-ax)*(cy-ay)-(by-ay)*(cx-ax);
        if(abs(area)<1e-6f)continue;
        int x0=max(0,int(ceil(min({ax,bx,cx})))),x1=min(w-1,int(floor(max({ax,bx,cx}))));
        int y0=max(0,int(ceil(min({ay,by,cy})))),y1=min(h-1,int(floor(max({ay,by,cy}))));
        for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){
            float j=((x-ax)*(cy-ay)-(y-ay)*(cx-ax))/area;
            float k=((bx-ax)*(y-ay)-(by-ay)*(x-ax))/area,l=1-j-k;
            if(min({l,j,k})<-.00001f)continue;
            int idx=y*w+x;
            if(shadow){
                light[idx]=max(light[idx],l*a.d+j*b.d+k*c.d);
                continue;
            }
            float z=l*a.z+j*b.z+k*c.z;
            if(z<=depth[idx])continue;
            depth[idx]=z;
            if(z<50){l*=a.z/z; j*=b.z/z; k*=c.z/z;}
            Color col=cols[i];
            if(a.u>=0){
                int u=int(l*a.u+j*b.u+k*c.u),v=int(l*a.v+j*b.v+k*c.v);
                auto tex=atlas+3*(v*2600+u);
                col={float(tex[0]),float(tex[1]),float(tex[2])};
            }
            int s=int(l*a.s+j*b.s+k*c.s),t=int(l*a.t+j*b.t+k*c.t);
            float d=l*a.d+j*b.d+k*c.d+.004f;
            float lum=1;
            if(s>=3 && t>=3 && s<S-3 && t<S-3){
                for(int m=-2;m<=2;m+=2)for(int p=-2;p<=2;p+=2)
                    if(light[(t+m)*S+s+p]>d)lum-=.024f;
            }
            rgb[3*idx]=min(255.f,col.r*lum);
            rgb[3*idx+1]=min(255.f,col.g*lum);
            rgb[3*idx+2]=min(255.f,col.b*lum);
        }
    }
}

extern "C" void draw(int w,int h,int n,const Vertex *pts,const Color *cols,
                     const unsigned char *atlas,unsigned char *rgb){
    vector<float> light(S*S,-100),depth(w*h,0);
    paint<true>(S,S,n,pts,cols,nullptr,light.data(),atlas,rgb);
    paint<false>(w,h,n,pts,cols,depth.data(),light.data(),atlas,rgb);
}
