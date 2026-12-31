using UnityEngine.Scripting;

namespace Handyman {
    static class Prompt {
        internal static string For(BlockValue value,EntityAlive who){
            var player=who as EntityPlayerLocal;
            if(player==null)return "";
            string keys=XUiUtils.GetBindingXuiMarkupString(player.playerInput.Activate)+XUiUtils.GetBindingXuiMarkupString(player.playerInput.PermanentActions.Activate);
            return string.Format(Localization.Get("vendingMachineActivate"),keys,value.Block.GetLocalizedBlockName());
        }
        internal static Vector3i Parent(Vector3i pos,BlockValue value){return value.ischild?value.Block.multiBlockPos.GetParentPos(pos,value):pos;}
    }
    // Opens the plant screen instead of the stock engine and fuel window, which a switchboard has no use for.
    [Preserve]
    public class BlockSwitchboard:BlockGenerator {
        public override bool HasBlockActivationCommands(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){return true;}
        public override string GetActivationText(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){return Prompt.For(v,who);}
        public override BlockActivationCommand[] GetBlockActivationCommands(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){
            var stock=base.GetBlockActivationCommands(w,v,Prompt.Parent(p,v),who);
            var open=new BlockActivationCommand("open","electric_power",true,false,null);
            return stock.Length<3?new[]{open}:new[]{open,stock[2]};
        }
        public override bool OnBlockActivated(string command,WorldBase w,Vector3i p,BlockValue v,EntityPlayerLocal player){
            if(command!="open")return base.OnBlockActivated(command,w,p,v,player);
            XUiC_Console.Open(player,"plant",Prompt.Parent(p,v));
            return true;
        }
    }
    [Preserve]
    public class BlockBreakerPanel:BlockPowered {
        public override string GetActivationText(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){return Prompt.For(v,who);}
        public override BlockActivationCommand[] GetBlockActivationCommands(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){
            return new[]{new BlockActivationCommand("open","electric_power",true,false,null),base.GetBlockActivationCommands(w,v,p,who)[0]};
        }
        public override bool OnBlockActivated(string command,WorldBase w,Vector3i p,BlockValue v,EntityPlayerLocal player){
            if(command!="open")return base.OnBlockActivated(command,w,p,v,player);
            XUiC_Console.Open(player,"lines",Prompt.Parent(p,v));
            return true;
        }
    }
    [Preserve]
    public class BlockTransferSwitch:BlockPowered {
        public override string GetActivationText(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){return Prompt.For(v,who);}
        public override BlockActivationCommand[] GetBlockActivationCommands(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){
            return new[]{new BlockActivationCommand("open","electric_power",true,false,null),base.GetBlockActivationCommands(w,v,p,who)[0]};
        }
        public override bool OnBlockActivated(string command,WorldBase w,Vector3i p,BlockValue v,EntityPlayerLocal player){
            if(command!="open")return base.OnBlockActivated(command,w,p,v,player);
            XUiC_Console.Open(player,"transfer",Prompt.Parent(p,v));
            return true;
        }
    }
    [Preserve]
    public class BlockServiceMeter:BlockPowered {
        public override string GetActivationText(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){return Prompt.For(v,who);}
        public override BlockActivationCommand[] GetBlockActivationCommands(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){
            return new[]{new BlockActivationCommand("open","electric_power",true,false,null),base.GetBlockActivationCommands(w,v,p,who)[0]};
        }
        public override bool OnBlockActivated(string command,WorldBase w,Vector3i p,BlockValue v,EntityPlayerLocal player){
            if(command!="open")return base.OnBlockActivated(command,w,p,v,player);
            XUiC_Console.Open(player,"meter",Prompt.Parent(p,v));
            return true;
        }
    }
}
