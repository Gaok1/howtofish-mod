using System;
using System.IO;
using ArquipelagoPerdido.Assets;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    // The second view is sampled only during the two transitions.
    internal sealed class TideWindow : RawImage
    {
        public float Progress;
        public bool Cracking;
        public Vector2 Focus;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var size=rectTransform.rect.size;
            var focus=Vector2.Scale(size,Focus);
            void Point(Vector2 pos, Color32 c) => vh.AddVert(pos,c,new Vector2(pos.x/size.x+.5f,pos.y/size.y+.5f));
            Color32 tint=Color.white;
            Point(focus,tint);
            const int n=96;
            for (int i=0;i<n;i++)
            {
                float a=i*Mathf.PI*2/n;
                float noise=Cracking ? Mathf.Sin(a*17)*.16f+Mathf.Cos(a*7)*.20f : .045f*Mathf.Sin(a*9+Time.time*7);
                float d=Progress*size.magnitude*(.98f+noise*(1-Progress));
                Vector2 v=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                Point(focus+v*d,tint);
                Point(focus+v*(d+6),new Color32(45,255,231,255));
                Point(focus+v*(d+25),new Color32(25,140,255,0));
                int u=1+3*i,w=1+3*((i+1)%n);
                vh.AddTriangle(0,u,w);
                for (int k=0;k<2;k++) { vh.AddTriangle(u+k,u+k+1,w+k); vh.AddTriangle(w+k,u+k+1,w+k+1); }
            }
        }
    }
    internal static partial class Arena
    {
        private static GameObject ring, fx, wave, rain, crack, whale, shoal, bow, stern;
        private static readonly Transform[] shards=new Transform[26];
        private static int built=-1,ack=-1,failed=-1;
        private static Vector3 home;
        private static Quaternion homeLook;
        private static Phase visualPhase;
        private static Camera second;
        private static RenderTexture buffer;
        private static TideWindow portal;
        private static GameObject panel;
        private static Texture2D ocean;
        private static Material seaMaterial;
        private static Mesh domeMesh;
        private static float born;
        private static GameObject Model(string id,Transform parent)
        {
            var go=Htfm.Spawn(Htfm.Load(id),parent,LayerMask.NameToLayer("Level"));
            if (id!="mare_conves" && id!="mare_plateia")
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
        private static void Sky(GameObject sky)
        {
            var part=sky.transform.Find("01_Abobada");
            if (!part) return;
            if (!seaMaterial)
            {
                var path=Path.Combine(Plugin.Dir,"art","mare_invertida","mare_oceano_4k.png");
                var shader=Shader.Find("Universal Render Pipeline/Unlit");
                if (!shader || !File.Exists(path)) return;
                ocean=new Texture2D(2,2);
                var load=typeof(ImageConversion).GetMethod("LoadImage",new[]{typeof(Texture2D),typeof(byte[]),typeof(bool)});
                if(load==null || !(bool)load.Invoke(null,new object[]{ocean,File.ReadAllBytes(path),true})) return;
                ocean.wrapMode=TextureWrapMode.Repeat;
                seaMaterial=new Material(shader);
                seaMaterial.SetTexture("_BaseMap",ocean);
                seaMaterial.SetFloat("_Cull",0);
                var src=part.GetComponent<MeshFilter>().sharedMesh;
                var ts=src.triangles; var vs=src.vertices;
                var points=new Vector3[ts.Length]; var uv=new Vector2[ts.Length];
                for (int i=0;i<ts.Length;i++)
                {
                    var v=points[i]=vs[ts[i]];
                    uv[i]=new Vector2(.5f+.5f*Mathf.Atan2(v.x,v.z)/Mathf.PI,.5f+Mathf.Asin(v.normalized.y)/Mathf.PI);
                    ts[i]=i;
                    if(i%3==2 && Mathf.Max(uv[i].x,Mathf.Max(uv[i-1].x,uv[i-2].x))-Mathf.Min(uv[i].x,Mathf.Min(uv[i-1].x,uv[i-2].x))>.5f)
                        for(int j=i-2;j<=i;j++) if(uv[j].x<.5f) uv[j].x++;
                }
                domeMesh=new Mesh {vertices=points,uv=uv,triangles=ts};
                domeMesh.RecalculateNormals();
            }
            part.GetComponent<MeshFilter>().sharedMesh=domeMesh;
            part.GetComponent<MeshRenderer>().sharedMaterial=seaMaterial;
        }
        private static void BuildDeck()
        {
            ClearRing();
            var p=Player.LocalPlayer;
            home=p.Transform.position;homeLook=p.Camera.CamTransform.rotation;
            ring=new GameObject("Maré Invertida");
            ring.transform.position=Seen.Center;
            Model("mare_conves",ring.transform); Model("mare_plateia",ring.transform);
            var sky=Model("mare_firmamento",ring.transform);
            try { Sky(sky); } catch(Exception e){Plugin.L.LogWarning("[arena] céu: "+e.Message);}
            whale=Model("mare_baleia",ring.transform);
            shoal=Model("mare_cardume",ring.transform);
            fx=new GameObject("Espuma");fx.transform.position=home-Vector3.up;
            wave=Model("fx_mare_onda",fx.transform);rain=Model("fx_mare_gotas",fx.transform);
            bow=Model("mare_proa",fx.transform);stern=Model("mare_popa",fx.transform);
            crack=Model("fx_mare_ruptura",ring.transform);crack.SetActive(false);
            var shard=Model("fx_mare_estilhaco",ring.transform);
            for (int i=0;i<shards.Length;i++)
            {
                shards[i]=(i==0?shard:Object.Instantiate(shard,ring.transform)).transform;
                shards[i].gameObject.SetActive(false);
            }
            fx.SetActive(false); born=Time.time;built=Seen.Serial;
        }
        private static void ClearView()
        {
            if (panel) Object.Destroy(panel);
            if (second) {second.enabled=false; second.targetTexture=null;Object.Destroy(second.gameObject);}
            if (buffer) {buffer.Release();Object.Destroy(buffer);}
            panel=null;second=null;buffer=null;portal=null;
        }
        private static void ClearRing()
        {
            ClearView();
            if(ring) Object.Destroy(ring);
            if(fx) Object.Destroy(fx);
            ring=fx=null;built=ack=-1;visualPhase=Phase.None;
        }
        private static void View(bool closing)
        {
            var cam=Player.LocalPlayer.Camera.Cam;
            second=new GameObject("Reflexo").AddComponent<Camera>();
            second.CopyFrom(cam);
            float k=Mathf.Min(1f,1280f/Screen.width);
            buffer=new RenderTexture(Mathf.RoundToInt(Screen.width*k),Mathf.RoundToInt(Screen.height*k),24);
            second.targetTexture=buffer; second.farClipPlane=closing?cam.farClipPlane:155;
            second.depth=cam.depth-3;
            if(closing) second.transform.SetPositionAndRotation(home+Vector3.up*.65f,homeLook);
            else
            {
                var spot=Slot(Seen.Center,Me,Seen.Fighters,!Seen.IsAlive(Me));
                var d=Seen.Center-spot;
                second.transform.SetPositionAndRotation(spot+Vector3.up*.65f,Quaternion.LookRotation(new Vector3(d.x,1,d.z)));
            }
            panel=new GameObject("Maré",typeof(RectTransform),typeof(Canvas));
            var canvas=panel.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=180;
            var go=new GameObject("Frente",typeof(RectTransform),typeof(CanvasRenderer));
            go.transform.SetParent(panel.transform,false);
            portal=go.AddComponent<TideWindow>();portal.texture=buffer;portal.raycastTarget=false;
            portal.Cracking=closing;
            var rt=portal.rectTransform;rt.anchorMin=Vector2.zero;rt.anchorMax=Vector2.one;rt.offsetMin=rt.offsetMax=Vector2.zero;
            var focus=cam.WorldToViewportPoint(Seen.Origin);
            portal.Focus=closing?new Vector2(0,.24f):Seen.Creator==Me?new Vector2(0,-.21f):
                new Vector2(Mathf.Clamp(focus.x-.5f,-.34f,.34f),-.11f);
        }
        private static void TideTick()
        {
            float age=Time.time-born;
            whale.transform.localPosition=new Vector3(21*Mathf.Sin(age*.16f),23+2*Mathf.Cos(age*.45f),19*Mathf.Cos(age*.16f));
            whale.transform.localRotation=Quaternion.Euler(6,age*.16f*Mathf.Rad2Deg,9*Mathf.Sin(age*.9f));
            shoal.transform.localPosition=new Vector3(30*Mathf.Sin(age*.32f),17,30*Mathf.Cos(age*.32f));
            shoal.transform.localRotation=Quaternion.Euler(0,age*.32f*Mathf.Rad2Deg,0);
            bool closing=Seen.Phase==Phase.Closing, opening=Seen.Phase==Phase.Opening;
            if (visualPhase!=Seen.Phase)
            {
                ClearView(); visualPhase=Seen.Phase;
                fx.SetActive(opening); crack.SetActive(closing);
                if(opening || closing)
                {
                    try {View(closing);} catch(Exception e){ClearView();Plugin.L.LogWarning("[arena] janela: "+e);}
                    string cue=closing?"mare_ruptura":"mare_abertura";
                    if(ModSounds.Ready && ModSounds.Get(cue)) AudioManager.PlayGlobalClip(ModSounds.Prefix+cue,false,.88f);
                }
            }
            if (!opening && !closing) return;
            float t=Mathf.Clamp01(1-(Seen.EndsAt-Time.time)/(closing?CloseTime:OpenTime));
            if (portal)
            {
                portal.Progress=Mathf.SmoothStep(0,1,Mathf.InverseLerp(closing?.31f:.24f,.98f,t));
                portal.SetVerticesDirty();
            }
            if(opening)
            {
                float r=.02f+Mathf.Pow(t,1.7f);
                wave.transform.localScale=new Vector3(r,r*1.55f,r);
                wave.transform.localRotation=Quaternion.Euler(0,t*49,0);
                rain.transform.localPosition=Vector3.up*Mathf.Lerp(-6,22,t*t);
                var axis=homeLook*Vector3.forward;axis.y=0;axis.Normalize();
                var q=Quaternion.LookRotation(axis);
                var loc=q*new Vector3(0,t*t*14,11);
                bow.transform.localPosition=loc;stern.transform.localPosition=loc;
                bow.transform.localRotation=q*Quaternion.Euler(Mathf.SmoothStep(0,180,t*1.72f),0,18*t);
                stern.transform.localRotation=q*Quaternion.Euler(-22*t,0,-15*t);
            }
            else
            {
                float s=Mathf.Clamp01(t*3);
                crack.transform.localScale=new Vector3(s,1,s);
                for(int i=0;i<shards.Length;i++)
                {
                    var tr=shards[i];tr.gameObject.SetActive(true);
                    float a=2.4f*i,b=14+i%9;
                    tr.localPosition=new Vector3(b*Mathf.Sin(a),36+i%8-t*t*125,b*Mathf.Cos(a));
                    tr.localRotation=Quaternion.Euler(t*320,i*43,t*160);
                }
            }
        }
        internal static void ClientTick()
        {
            try
            {
                if (!Inside(Seen.Phase) || IslandManager.IsLoading || !Player.LocalPlayer)
                { if(ring || panel) ClearRing(); }
                else if (failed!=Seen.Serial)
                {
                    if (!ring || built!=Seen.Serial) BuildDeck();
                    TideTick();
                    if (ack!=Seen.Serial) {ack=Seen.Serial;Plugin.L.LogInfo("[arena] arena "+ack+" montada neste jogo, avisando o servidor");Send(Act.Ready,ack);}
                }
                Hud();
            }
            catch(Exception e)
            {
                Plugin.L.LogError("[arena] cliente: "+e);
                if(Inside(Seen.Phase)) {failed=Seen.Serial;Handshake.ReportFault(e.GetType().Name+": "+e.Message);Send(Act.Failed,failed);}
                ClearRing();
            }
        }
    }
}
