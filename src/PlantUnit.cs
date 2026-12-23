using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Handyman {
    public class PlantUnit {
        public int X,Y,Z;
        public string Owner,Name;
        public bool At(int x,int y,int z){return X==x && Y==y && Z==z;}
    }

    public sealed partial class UtilityBook {
        public List<PlantUnit> Units=new List<PlantUnit>();
        public IEnumerable<PlantUnit> Plant(string owner,string name){
            return Units.Where(u=>u.Owner==owner && String.Equals(u.Name,name,StringComparison.OrdinalIgnoreCase));
        }
        // The game adapter checks the vanilla bank owner before calling this.
        public void RegisterUnit(string owner,string name,int x,int y,int z){
            Require(For(owner).Company!=null,"Create a company first.");
            Require(name!=null && Regex.IsMatch(name,@"\A[A-Za-z0-9_-]{2,24}\z"),"Use a plant name with 2-24 letters, numbers, underscores or hyphens.");
            Require(!Units.Any(u=>u.At(x,y,z)),"Bank already registered. Use /hm unbind beside it first.");
            var plant=Plant(owner,name).FirstOrDefault();
            Units.Add(new PlantUnit{Owner=owner,Name=plant==null?name:plant.Name,X=x,Y=y,Z=z});
        }
        public void UnregisterUnit(string actor,int x,int y,int z){
            var unit=Units.FirstOrDefault(u=>u.At(x,y,z));
            Require(unit!=null && unit.Owner==actor,"No bank registered to you here.");
            ReleaseUnit(x,y,z);
            Units.Remove(unit);
        }
        public bool DestroyUnit(int x,int y,int z){
            ReleaseUnit(x,y,z);
            return Units.RemoveAll(u=>u.At(x,y,z))>0;
        }
    }
}
