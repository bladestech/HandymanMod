using System;
using System.Linq;
using System.Globalization;

namespace Handyman {
    public sealed partial class UtilityBook {
        public static string Credits(long value){
            return (value/(decimal)Unit).ToString("0.######",CultureInfo.InvariantCulture);
        }
        public string Statement(string actor) {
            var a=For(actor);
            var sales=Contracts.Where(c=>c.OwnerId==actor).ToArray();
            var purchases=Contracts.Where(c=>c.CustomerId==actor).ToArray();
            var live=sales.Where(c=>c.Status==ServiceAgreementStatus.Accepted);
            var suppliers=purchases.Where(c=>c.Status==ServiceAgreementStatus.Accepted);
            return (a.Company??"Personal")+" | "+live.Select(c=>c.CustomerId).Distinct().Count()+" customers, "+
                suppliers.Select(c=>c.OwnerId).Distinct().Count()+" suppliers | lifetime sales "+Credits(sales.Sum(c=>c.TotalMicroCredits))+
                ", purchases "+Credits(purchases.Sum(c=>c.TotalMicroCredits))+", balance "+Credits(a.Balance)+" test credits.";
        }

        public string Page(string actor,int page){
            const int size=6;
            var rows=Contracts.Where(c=>c.OwnerId==actor || c.CustomerId==actor).Reverse().ToArray();
            int pages=Math.Max(1,(rows.Length+size-1)/size);
            Require(page>0 && page<=pages,"Use a page from 1 to "+pages+".");
            if(rows.Length==0)return "No agreements yet.";
            var codes=rows.Skip((page-1)*size).Take(size).Select(c=>"#"+c.Number+" "+(c.OwnerId==actor?"sell":"buy")+" "+c.Status);
            return "Page "+page+"/"+pages+" | "+String.Join(", ",codes.ToArray())+". Use /hm show <number>.";
        }
    }
}
