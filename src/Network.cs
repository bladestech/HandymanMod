using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Scripting;

namespace Handyman {
    // Client to server: which page is open and which button was pressed.
    [Preserve]
    public class NetPackageHmAsk:NetPackage {
        string page="",act="";
        Vector3i pos;
        int sheet;
        static readonly Dictionary<int,float> heard=new Dictionary<int,float>();
        public override NetPackageDirection PackageDirection {get{return NetPackageDirection.ToServer;}}
        public NetPackageHmAsk Setup(string page,Vector3i pos,int sheet,string act){this.page=page;this.pos=pos;this.sheet=sheet;this.act=act??"";return this;}
        public override void read(PooledBinaryReader r){page=r.ReadString();pos=new Vector3i(r.ReadInt32(),r.ReadInt32(),r.ReadInt32());sheet=r.ReadInt32();act=r.ReadString();}
        public override void write(PooledBinaryWriter w){base.write(w);w.Write(page);w.Write(pos.x);w.Write(pos.y);w.Write(pos.z);w.Write(sheet);w.Write(act);}
        public override void ProcessPackage(World world,GameManager game){
            var who=Commands.For(Sender);
            if(world==null || who==null || !who.Ready || page.Length>16 || act.Length>80)return;
            float last;
            if(act.StartsWith("got:",StringComparison.Ordinal)){Panel.Handle(HandymanMod.Book,who,"note",pos,0,act);return;}
            if(heard.TryGetValue(who.Number,out last) && Time.realtimeSinceStartup>=last && Time.realtimeSinceStartup-last<(act==""?.4f:page=="duct" || page=="wire"?.25f:.1f)){
                if(Panel.Packs(act))Sender.SendPackage(NetPackageManager.GetPackage<NetPackageHmPanel>().Setup(false,"note",pos,new Dictionary<string,string>{{"settled","1"},{"said","One moment, then try again."}}));
                return;
            }
            heard[who.Number]=Time.realtimeSinceStartup;
            Sender.SendPackage(NetPackageManager.GetPackage<NetPackageHmPanel>().Setup(false,page,pos,Panel.Handle(HandymanMod.Book,who,page,pos,sheet,act)));
        }
    }
    // Server to client: everything a page shows.
    [Preserve]
    public class NetPackageHmPanel:NetPackage {
        bool open;
        string page="";
        Vector3i pos;
        Dictionary<string,string> data=new Dictionary<string,string>();
        public override NetPackageDirection PackageDirection {get{return NetPackageDirection.ToClient;}}
        public NetPackageHmPanel Setup(bool open,string page,Vector3i pos,Dictionary<string,string> data){this.open=open;this.page=page;this.pos=pos;this.data=data;return this;}
        public override void read(PooledBinaryReader r){
            open=r.ReadBoolean();page=r.ReadString();pos=new Vector3i(r.ReadInt32(),r.ReadInt32(),r.ReadInt32());
            int n=r.ReadInt32();
            data=new Dictionary<string,string>();
            for(int i=0;i<n;i++){string k=r.ReadString();data[k]=r.ReadString();}
        }
        public override void write(PooledBinaryWriter w){
            base.write(w);
            w.Write(open);w.Write(page);w.Write(pos.x);w.Write(pos.y);w.Write(pos.z);w.Write(data.Count);
            foreach(var p in data){w.Write(p.Key);w.Write(p.Value??"");}
        }
        public override void ProcessPackage(World world,GameManager game){if(world!=null)XUiC_Console.Receive(open,page,pos,data);}
    }
    // Server to client: needle positions for machines within sight.
    [Preserve]
    public class NetPackageHmGauges:NetPackage {
        List<KeyValuePair<Vector3i,GridReading>> list=new List<KeyValuePair<Vector3i,GridReading>>();
        public override NetPackageDirection PackageDirection {get{return NetPackageDirection.ToClient;}}
        public NetPackageHmGauges Setup(List<KeyValuePair<Vector3i,GridReading>> l){list=l;return this;}
        public override void read(PooledBinaryReader r){
            int n=r.ReadUInt16();
            list=new List<KeyValuePair<Vector3i,GridReading>>(n);
            for(int i=0;i<n;i++)list.Add(new KeyValuePair<Vector3i,GridReading>(new Vector3i(r.ReadInt32(),r.ReadInt32(),r.ReadInt32()),
                new GridReading{A=r.ReadSingle(),B=r.ReadSingle(),C=r.ReadSingle(),Watts=r.ReadInt32(),Lamps=r.ReadInt32(),Kwh=r.ReadSingle()}));
        }
        public override void write(PooledBinaryWriter w){
            base.write(w);
            w.Write((ushort)list.Count);
            foreach(var p in list){w.Write(p.Key.x);w.Write(p.Key.y);w.Write(p.Key.z);w.Write(p.Value.A);w.Write(p.Value.B);w.Write(p.Value.C);w.Write(p.Value.Watts);w.Write(p.Value.Lamps);w.Write(p.Value.Kwh);}
        }
        public override void ProcessPackage(World world,GameManager game){foreach(var p in list)GridMotion.Latest[p.Key]=p.Value;}
    }

    // Server to client: the ducts and control wires to draw. Sent only when they change.
    [Preserve]
    public class NetPackageHmDucts:NetPackage {
        string text="";
        public override NetPackageDirection PackageDirection {get{return NetPackageDirection.ToClient;}}
        public NetPackageHmDucts Setup(string t){text=t;return this;}
        public override void read(PooledBinaryReader r){text=r.ReadString();}
        public override void write(PooledBinaryWriter w){base.write(w);w.Write(text);}
        public override void ProcessPackage(World world,GameManager game){if(world!=null)DuctView.Set(text);}
    }

    // Once a second, tells each player what the instruments around them show.
    static class Gauges {
        const float Sight=36;
        static float due;
        internal static void Reset(){due=0;}
        internal static void Tick(){
            if(Time.realtimeSinceStartup<due)return;
            due=Time.realtimeSinceStartup+1;
            try{Send();}
            catch(Exception e){due=Time.realtimeSinceStartup+30;Debug.LogWarning("[Handyman] Instruments paused for 30 seconds. Power and billing are unaffected. "+e);}
        }
        // Room air matters more than needles, so a fault in one never stops the other.
        static void Air(EntityPlayer player,ClientInfo client){
            try{Climate.Tell(player,client);if(player!=null)Climate.Show(player.position,player.entityId,client);}
            catch(Exception e){if(Time.realtimeSinceStartup>=quiet){quiet=Time.realtimeSinceStartup+60;Debug.LogWarning("[Handyman] A player's room temperature could not be sent. "+e);}}
        }
        static float quiet;
        static void Send(){
            var world=GameManager.Instance.World;
            if(world==null || HandymanMod.Book==null || PowerManager.Instance==null)return;
            var made=new Dictionary<PowerItem,GridReading>();
            // Someone who leaves starts with a clean view next time, so forget what they were shown.
            if(Climate.Drawn.Count>0){
                var here=new HashSet<int>(SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.List.Where(c=>c.loginDone).Select(c=>c.entityId));
                var me=world.GetPrimaryPlayer();if(me!=null)here.Add(me.entityId);
                foreach(int gone in Climate.Drawn.Keys.Where(k=>!here.Contains(k)).ToArray())Climate.Drawn.Remove(gone);
            }
            foreach(var client in SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.List){
                var player=client.loginDone?world.GetEntity(client.entityId):null;
                if(player==null)continue;
                Air(player as EntityPlayer,client);
                var near=Around(player.position,made);
                if(near.Count>0)client.SendPackage(NetPackageManager.GetPackage<NetPackageHmGauges>().Setup(near));
            }
            if(GameManager.IsDedicatedServer)return;
            var host=world.GetPrimaryPlayer();
            if(host!=null)Air(host,null);
            if(host!=null)foreach(var p in Around(host.position,made))GridMotion.Latest[p.Key]=p.Value;
        }
        static List<KeyValuePair<Vector3i,GridReading>> Around(Vector3 at,Dictionary<PowerItem,GridReading> made){
            var list=new List<KeyValuePair<Vector3i,GridReading>>();
            foreach(var s in PowerManager.Instance.PowerSources)if(HandymanMod.PlantBlock(s.BlockID))Add(s,at,made,list);
            foreach(var m in HandymanMod.Book.Sites){
                var node=HandymanMod.MeterNode(m.Meter);
                if(node!=null)Add(node,at,made,list);
            }
            foreach(var m in HandymanMod.Book.Machines){
                var p=new Vector3i(m.X,m.Y,m.Z);
                if((p.ToVector3()-at).sqrMagnitude>Sight*Sight)continue;
                var node=PowerManager.Instance.GetPowerItemByWorldPos(p);
                if(Breakers.IsWallPanel(node))Add(node,at,made,list);
            }
            foreach(var t in HandymanMod.Book.Transfers){
                if((new Vector3(t.X,t.Y,t.Z)-at).sqrMagnitude>Sight*Sight)continue;
                var node=Transfer.Node(t);
                if(node!=null)Add(node,at,made,list);
            }
            foreach(var c in HandymanMod.Book.Climate){
                var p=Climate.At(c);
                if(list.Count<200 && (p.ToVector3()-at).sqrMagnitude<=Sight*Sight)list.Add(new KeyValuePair<Vector3i,GridReading>(p,Climate.Read(HandymanMod.Book,c)));
            }
            foreach(var c in HandymanMod.Book.Cold){
                var p=Cold.At(c);
                if(list.Count<200 && (p.ToVector3()-at).sqrMagnitude<=Sight*Sight)list.Add(new KeyValuePair<Vector3i,GridReading>(p,Cold.Read(HandymanMod.Book,c)));
            }
            return list;
        }
        static void Add(PowerItem s,Vector3 at,Dictionary<PowerItem,GridReading> made,List<KeyValuePair<Vector3i,GridReading>> list){
            if(list.Count>=200 || (s.Position.ToVector3()-at).sqrMagnitude>Sight*Sight)return;
            GridReading r;
            if(!made.TryGetValue(s,out r))made.Add(s,r=Read(s));
            list.Add(new KeyValuePair<Vector3i,GridReading>(s.Position,r));
        }
        // From bit 16 up, one bit for each breaker handle that hangs down. A trip also lights the warning lamp.
        static int Thrown(PowerItem panel,int warn){
            int bits=0;
            for(int i=0;i<Math.Min(9,panel.Children.Count);i++){
                var b=Breakers.Of(panel.Children[i]);
                if(b==null || !b.Open)continue;
                bits|=1<<(16+i);
                if(b.Tripped)bits|=warn;
            }
            return bits;
        }
        // Lamp order matches art/instruments.py.
        internal static GridReading Read(PowerItem item){
            if(Transfer.Is(item))return Transfer.Read(item);
            var r=new GridReading();
            if(HandymanMod.Worn(item.BlockID)==HandymanMod.MeterBlock){
                int watts,net;
                SourceTick.Measure(item,out watts,out net);
                r.Watts=net;r.Kwh=(float)Panel.Kwh(HandymanMod.Total(item.Position));r.Lamps=item.IsPowered?1:0;
                return r;
            }
            if(Breakers.IsWallPanel(item)){
                r.Lamps=item.IsPowered?1<<9:0;
                for(int i=0;i<Math.Min(9,item.Children.Count);i++){
                    r.Watts+=Breakers.Watts(item.Children[i]);
                    if(item.Children[i].IsPowered)r.Lamps|=1<<i;
                }
                r.Lamps|=Thrown(item,1<<10);
                r.A=r.Watts/3000f;
                return r;
            }
            var s=(PowerSource)item;
            r.Watts=s.LastPowerUsed;
            var g=s as PowerGenerator;
            if(PlantPool.IsBoard(s)){
                var f=PlantPool.Read(g)??new PlantPool.Flow();
                r.A=f.Budget==0?0:f.Used/(float)f.Budget;
                r.B=f.Size==0?0:(float)(f.Left/f.Size);
                r.C=f.TankMax==0?0:(float)(f.Tank/f.TankMax);
                bool reserve=f.CellCount+f.FuelCount>0 && r.B<.2f && r.C<.15f;
                r.Lamps=(f.Sun>0?1:0)|(f.Cell>0?2:0)|(f.Fuel>0?4:0)|(s.IsOn && f.Budget>0?8:0)|(reserve?16:0)|(!s.IsOn || f.Shed?32:0);
                if(s.IsOn && f.Budget>0)for(int i=0;i<Math.Min(9,s.Children.Count);i++)if(s.Children[i].IsPowered)r.Lamps|=64<<i;
                r.Lamps|=Thrown(s,32);
            }else if(g!=null){
                r.A=g.LastPowerUsed/3000f;
                r.C=g.MaxFuel==0?0:g.CurrentFuel/(float)g.MaxFuel;
                r.Lamps=(g.IsOn?1:0)|(PlantPool.Owns(g)?2:0)|(g.LastPowerUsed>0?4:0)|(r.C>0 && r.C<.15f?8:0)|(g.CurrentFuel==0?16:0);
            }else if(s is PowerBatteryBank){
                double left=0,size=0;
                PlantPool.Cells(s,ref left,ref size);
                r.B=size==0?0:(float)(left/size);
                r.Lamps=(1<<Mathf.CeilToInt(r.B*5))-1;
            }
            return r;
        }
    }
}
