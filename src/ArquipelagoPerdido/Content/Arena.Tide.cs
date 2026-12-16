using System;
using ArquipelagoPerdido.Assets;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ArquipelagoPerdido.Content
{
    internal static partial class Arena
    {
        private static GameObject ring, whale, shoal;
        private static int built=-1,ack=-1,failed=-1;
        private static Phase visualPhase;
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
                var shader=Shader.Find("Universal Render Pipeline/Unlit");
                if (!shader) return;
                ocean=ReadMap("mare_oceano_4k");
                if (!ocean) return;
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
            oceanRoof=part;
            part.GetComponent<MeshFilter>().sharedMesh=domeMesh;
            part.GetComponent<MeshRenderer>().sharedMaterial=seaMaterial;
        }
        private static void BuildDeck()
        {
            ClearRing();
            ring=new GameObject("Maré Invertida");
            ring.transform.position=Seen.Center;
            var deck=Model("mare_conves",ring.transform); var stands=Model("mare_plateia",ring.transform);
            var sky=Model("mare_firmamento",ring.transform);
            try { Sky(sky); } catch(Exception e){Plugin.L.LogWarning("[arena] céu: "+e.Message);}
            whale=Model("mare_baleia",ring.transform);
            shoal=Model("mare_cardume",ring.transform);
            PrepareUnfold(deck,stands);
            born=Time.time;built=Seen.Serial;
        }
        private static void ClearRing()
        {
            if(ring) Object.Destroy(ring);
            ring=null;built=ack=-1;visualPhase=Phase.None;
            fracture?.Clear();
            fracture=null; oceanRoof=null;
            ClearDeckVoid();
            pieces.Clear(); waiting.Clear();
            for (int i = 0; i < cascades.Length; i++) Release(ref cascades[i]);
            DestroyMats(deckMats);
        }
        private static void TideTick()
        {
            float age=Time.time-born;
            whale.transform.localPosition=new Vector3(21*Mathf.Sin(age*.16f),23+2*Mathf.Cos(age*.45f),19*Mathf.Cos(age*.16f));
            whale.transform.localRotation=Quaternion.Euler(6,age*.16f*Mathf.Rad2Deg,9*Mathf.Sin(age*.9f));
            shoal.transform.localPosition=new Vector3(30*Mathf.Sin(age*.32f),17,30*Mathf.Cos(age*.32f));
            shoal.transform.localRotation=Quaternion.Euler(0,age*.32f*Mathf.Rad2Deg,0);
            UnfoldTick();
            bool closing=Seen.Phase==Phase.Closing;
            if (visualPhase!=Seen.Phase)
            {
                visualPhase=Seen.Phase;
                if(closing && ModSounds.Ready && ModSounds.Get("mare_ruptura")) AudioManager.PlayGlobalClip(ModSounds.Prefix+"mare_ruptura",false,.88f);
                if(closing) { BeginRupture(); SplitOcean(); }
            }
            if (!closing) return;
            float t=Mathf.Clamp01(1-(Seen.EndsAt-Time.time)/CloseTime);
            fracture?.Tick(t);
            if (fracture != null)
            {
                deckNight.Sky(3*t, 0);
                ReturnWave(t);
            }
            FloodDeck(t);
            RuptureTick(t);
        }
        internal static void ClientTick()
        {
            try { SombraTick(); }
            catch(Exception e) { Plugin.L.LogError("[arena] sombra: "+e); ClearSombra(); }
            try { FlashTick(); }
            catch(Exception e) { Plugin.L.LogError("[arena] clarão: "+e); }
            try { FeiticoTick(); }
            catch(Exception e) { Plugin.L.LogError("[arena] feitiço: "+e); ClearSpell(); }
            try
            {
                if (!Inside(Seen.Phase) || IslandManager.IsLoading || !Player.LocalPlayer)
                { if(ring) ClearRing(); }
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
