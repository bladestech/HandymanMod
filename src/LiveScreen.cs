using System;
using System.IO;
using UnityEngine;

namespace Handyman {
    // The smart thermostat's round display. It draws the room's temperature, the target and a ring of ticks
    // that glows orange while heating and blue while cooling. Redrawn only when something on it changes.
    sealed class LiveScreen {
        internal const int Size=256;
        const int SheetWidth=640,SheetHeight=160;
        static readonly Color32 Off=new Color32(3,4,5,255);
        static float[] sheet; // Digits and words from art/dials.py, drawn at the size they appear.
        readonly Renderer face;
        Texture2D picture;
        Material own;
        string shown;
        internal LiveScreen(Renderer face){this.face=face;}

        internal static int Degrees(float scaled){return Mathf.RoundToInt(scaled*80+30);}
        internal void Show(GridReading r,bool known){
            if(face==null)return;
            int room=Degrees(r.A),target=Degrees(r.B),way=(r.Lamps&1)!=0?1:(r.Lamps&2)!=0?-1:0;
            string now=known?room+"/"+target+"/"+way:"off";
            if(now==shown)return;
            shown=now;
            if(picture==null){
                picture=new Texture2D(Size,Size,TextureFormat.RGBA32,true,false){name="hmScreen",wrapMode=TextureWrapMode.Clamp,anisoLevel=6,mipMapBias=-.5f};
                own=new Material(face.sharedMaterial){name="hmScreenLive"};
                own.SetTexture("_MainTex",picture);own.SetTexture("_Emissive",picture);
                own.SetColor("_EmissionColor",new Color(.95f,.95f,.95f));
                face.sharedMaterial=own;
            }
            picture.SetPixels32(Draw(room,target,way,known));
            picture.Apply(true);
        }
        internal void Close(){
            if(picture!=null)UnityEngine.Object.Destroy(picture);
            if(own!=null)UnityEngine.Object.Destroy(own);
        }
        // Rows run from the bottom up, as Unity stores them.
        internal static Color32[] Draw(int room,int target,int way,bool known){
            var p=new Color32[Size*Size];
            for(int i=0;i<p.Length;i++)p[i]=Off;
            if(!known)return p;
            var tone=way>0?new Color(1,.42f,.08f):way<0?new Color(.16f,.55f,1):new Color(.72f,.80f,.84f);
            float a=Turn(room),b=Turn(target),low=Mathf.Min(a,b),high=Mathf.Max(a,b);
            for(int y=0;y<Size;y++)for(int x=0;x<Size;x++){
                float u=x-(Size-1)/2f,v=y-(Size-1)/2f,far=Mathf.Sqrt(u*u+v*v);
                if(far<88 || far>123)continue;
                float at=Mathf.Atan2(u,v)*Mathf.Rad2Deg;
                if(Mathf.Abs(at)>137)continue;
                float tick=Mathf.Round(at/3)*3;
                float edge=Mathf.Clamp01(1.9f-Mathf.Abs(at-tick)*Mathf.Deg2Rad*far)*Mathf.Clamp01(far-94)*Mathf.Clamp01(118-far);
                var c=tick>=low-1.5f && tick<=high+1.5f && way!=0?tone:tone*.30f;
                // The target stands out as one longer, wider white mark.
                float mark=Mathf.Clamp01(3.2f-Mathf.Abs(at-b)*Mathf.Deg2Rad*far)*Mathf.Clamp01(far-88.5f)*Mathf.Clamp01(122-far);
                c=Color.Lerp(c*edge,Color.white,mark);
                p[y*Size+x]=new Color(Mathf.Max(c.r,Off.r/255f),Mathf.Max(c.g,Off.g/255f),Mathf.Max(c.b,Off.b/255f),1);
            }
            Number(p,room,64,0,96,57,Color.white);
            Number(p,target,20,96,34,188,tone);
            if(way!=0)Blit(p,way>0?0:160,130,160,30,(Size-160)/2,157,tone);
            else Blit(p,320,130,160,30,(Size-160)/2,157,tone);
            return p;
        }
        static float Turn(int degrees){return Mathf.Clamp((degrees-70)/40f,-1,1)*135;}
        // Digits sit in cells of one width, so a changing number never shifts about.
        static void Number(Color32[] p,int value,int wide,int row,int high,int top,Color c){
            string s=value.ToString();
            for(int i=0;i<s.Length;i++){
                if(s[i]=='-'){ // The sheet has digits only.
                    int left=Size/2-s.Length*wide/2+i*wide,thick=Math.Max(2,high/11),y0=top+high/2-thick/2;
                    for(int y=y0;y<y0+thick;y++)for(int x=left+wide/4;x<left+wide*7/8;x++)p[(Size-1-y)*Size+x]=c;
                    continue;
                }
                if(s[i]<'0' || s[i]>'9')continue;
                Blit(p,(s[i]-'0')*wide,row,wide,high,Size/2-s.Length*wide/2+i*wide,top,c);
            }
        }
        static void Blit(Color32[] p,int fromX,int fromY,int w,int h,int x,int top,Color c){
            if(sheet==null)sheet=Load();
            for(int j=0;j<h;j++)for(int i=0;i<w;i++){
                int px=x+i,py=Size-1-(top+j);
                float a=sheet[(SheetHeight-1-(fromY+j))*SheetWidth+fromX+i];
                if(a<.02f || px<0 || px>=Size || py<0 || py>=Size)continue;
                p[py*Size+px]=Color.Lerp(p[py*Size+px],c,a);
            }
        }
        static float[] Load(){
            var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            if(!ImageConversion.LoadImage(t,File.ReadAllBytes(Path.Combine(GridModels.Folder,"digits.jpg"))) || t.width!=SheetWidth || t.height!=SheetHeight)throw new InvalidDataException("Unreadable digits.jpg");
            var from=t.GetPixels32();var to=new float[from.Length];
            for(int i=0;i<to.Length;i++)to[i]=from[i].r/255f;
            UnityEngine.Object.Destroy(t);
            return to;
        }
    }
}
