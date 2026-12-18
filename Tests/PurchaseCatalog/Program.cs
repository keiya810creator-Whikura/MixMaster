using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using MixMaster.Core;
using UnityEngine.Purchasing;

namespace UnityEngine {
    [AttributeUsage(AttributeTargets.Class)] public class DisallowMultipleComponent : Attribute {}
    public class MonoBehaviour {
        protected T GetComponent<T>() where T:class => MixMaster.Core.SaveManager.Device as T;
        protected void Destroy(object o) {}
    }
    public static class Debug { public static void LogWarning(string s, object o){} }
    public enum RuntimePlatform { IPhonePlayer, Android }
    public static class Application { public static bool isMobilePlatform=true,isEditor=false;
        public static RuntimePlatform platform=RuntimePlatform.IPhonePlayer; }
}

namespace MixMaster.Core {
    public class SaveManager {public static readonly SaveManager Device=new(); public bool IsInitialized=true, IsWriteProtected; public bool SaveGame()=>!IsWriteProtected;}
    public static class LongMath {public static long SaturatingAdd(long a,long b)=>a > long.MaxValue-b ? long.MaxValue : a+b;}
}

namespace UnityEngine.Purchasing {
    public class PurchaseInfo { public string TransactionID; }
    public class CartItem {public Product Product;public int Quantity=1;}
    public class Cart {public List<CartItem> Items()=>new();}
    public class Order {public Cart CartOrdered=new();public PurchaseInfo Info=new();}
    public class PendingOrder:Order {}
    public class FailedOrder:Order {}
    public class DeferredOrder:Order {}
    public class Orders {public List<Order> ConfirmedOrders=new();public List<PendingOrder> PendingOrders=new();}
    public class ProductFetchFailed {}
    public class StoreConnectionFailureDescription {}
    public class PurchasesFetchFailureDescription {}
    public enum ProductType {NonConsumable,Consumable}
    public class ProductDefinition {
        public readonly string id;
        public readonly ProductType type;
        public ProductDefinition(string i,ProductType t){id=i;type=t;}
    }
    public class ProductMetadata { public string localizedPriceString="price"; }
    public class Product {
        public ProductDefinition definition;
        public ProductMetadata metadata=new();
        public bool availableToPurchase=true;
    }
    public static class UnityIAPServices {public static StoreController Instance;public static StoreController StoreController()=>Instance;}
    public class StoreController {
        public event Action<List<Product>> OnProductsFetched;
        public event Action<ProductFetchFailed> OnProductsFetchFailed;
        public event Action<StoreConnectionFailureDescription> OnStoreDisconnected;
        public event Action<PendingOrder> OnPurchasePending;
        public event Action<Orders> OnPurchasesFetched;
        public event Action<PurchasesFetchFailureDescription> OnPurchasesFetchFailed;
        public event Action<FailedOrder> OnPurchaseFailed;
        public event Action<DeferredOrder> OnPurchaseDeferred;
        public event Action<Order> OnPurchaseConfirmed;
        public bool ImmediateOwnershipResponse;
        public bool InitialOwnershipFails;
        public int FetchCount, OwnershipRequests;
        public List<ProductDefinition> LastRequested=new();
        public readonly HashSet<string> Catalog=new();
        public string PurchasedId;
        private Dictionary<string,Product> products=new();
        public void ProcessPendingOrdersOnPurchasesFetched(bool b){}
        public Task Connect()=>Task.CompletedTask;
        public Product GetProductById(string id)=>products.GetValueOrDefault(id);
        public void RestoreTransactions(Action<bool,string> cb){FetchPurchases();cb(true,null);}
        public void PurchaseProduct(string id){PurchasedId=id;}
        public void ConfirmPurchase(PendingOrder order)=>OnPurchaseConfirmed?.Invoke(order);
        public void FetchPurchases(){
            OwnershipRequests++;
            if(ImmediateOwnershipResponse) CompleteOwnership();
        }
        public void CompleteOwnership(){
            if(InitialOwnershipFails) OnPurchasesFetchFailed?.Invoke(new());
            else OnPurchasesFetched?.Invoke(new());
        }
        public void Disconnect()=>OnStoreDisconnected?.Invoke(new());
        public void FetchProductsWithNoRetries(List<ProductDefinition> definitions){
            FetchCount++;
            LastRequested=definitions;
            products=definitions.Where(d=>Catalog.Contains(d.id)).ToDictionary(d=>d.id,d=>new Product{definition=d});
            // Unity IAP 5.4.4 FetchProductsUseCase:
            // first success for returned products, then failure for the missing subset.
            if(products.Count>0) OnProductsFetched?.Invoke(products.Values.ToList());
            if(products.Count<definitions.Count) OnProductsFetchFailed?.Invoke(new());
        }
    }
}

public static class Program {
    static int nr;
    static void Check(bool value,string message){
        if(!value) throw new Exception("FAIL "+message);
        Console.WriteLine("OK "+message);nr++;
    }
    static void Invoke(PurchaseManager manager,string method)=>manager.GetType().GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(manager,null);
    static (PurchaseManager,StoreController) Start(string[] catalog,bool immediate=false,bool ownershipFails=false){
        var store=new StoreController{ImmediateOwnershipResponse=immediate,InitialOwnershipFails=ownershipFails};
        store.Catalog.UnionWith(catalog);
        UnityIAPServices.Instance=store;
        var manager=new PurchaseManager();
        Invoke(manager,"Awake");
        Invoke(manager,"Connect");
        return (manager,store);
    }
    public static void Main(){
        var all = PurchaseManager.ProductIds;
        {
            var (m,s)=Start(all,immediate:true);
            Check(all.All(m.CanBuy),"before protection, catalog is ready");
            SaveManager.Device.IsWriteProtected=true;
            Check(all.All(id=>!m.CanBuy(id)),"write-protected save disables purchases");
            m.Buy(PurchaseManager.AdSkipId);
            Check(s.PurchasedId==null,"write-protected save does not submit purchase to store");
            m.RestorePurchases();
            Check(m.Status.Contains("セーブを読み込めない") && s.OwnershipRequests==1,"write-protected save does not fetch restoration");
            SaveManager.Device.IsWriteProtected=false;
            Invoke(m,"OnDestroy");
        }

        var partial=all.Where(id=>id!=PurchaseManager.SmallCharmId).ToArray();
        foreach(bool immediate in new[]{false,true}) {
            var (m,s)=Start(partial,immediate);
            Check(s.OwnershipRequests==1,"partial fetch starts ownership once");
            if(!immediate) Check(!m.CanBuy(PurchaseManager.AdSkipId),"waiting for async ownership");
            if(!immediate) s.CompleteOwnership();
            Check(partial.All(m.CanBuy),"available products purchasable following partial fetch (immediate="+immediate+")");
            Check(!m.CanBuy(PurchaseManager.SmallCharmId),"missing SKU stays unavailable");
            m.Buy(PurchaseManager.SmallCharmId);
            Check(s.PurchasedId==null,"unavailable product blocks purchase callback");
            m.Buy(PurchaseManager.AdSkipId);
            Check(s.PurchasedId==PurchaseManager.AdSkipId,"available product opens purchase flow");
            Invoke(m,"OnDestroy");
        }

        {
            var (m,s)=Start(Array.Empty<string>());
            Check(s.OwnershipRequests==0,"no ownership fetch on total failure");
            Check(all.All(id=>!m.CanBuy(id)) && m.Status=="商品情報を取得できませんでした。","zero results fail normally");
            s.Catalog.UnionWith(all);
            m.RestorePurchases();
            Check(s.FetchCount==2 && s.OwnershipRequests==1,"requery after total failure");
            s.CompleteOwnership();
            Check(all.All(m.CanBuy),"all products available following successful retry");
            Check(s.LastRequested.Where(d=>d.type==ProductType.NonConsumable).Select(d=>d.id).SequenceEqual(all.Take(2)),"non-consumable types unchanged");
            Check(s.LastRequested.Where(d=>d.type==ProductType.Consumable).Select(d=>d.id).SequenceEqual(all.Skip(2)),"consumable types unchanged");

            s.Disconnect();
            Check(all.All(id=>!m.CanBuy(id)),"real disconnect still disables buying");
            s.Catalog.Clear();
            m.RestorePurchases();
            Check(s.FetchCount==3 && m.Status=="商品情報を取得できませんでした。","next total failure is not ignored after successful query");
            Invoke(m,"OnDestroy");
        }

        {
            var (m,s)=Start(partial,immediate:true,ownershipFails:true);
            Check(all.All(id=>!m.CanBuy(id)) && m.Status=="購入情報を取得できませんでした。","partial catalog update does not mask genuine ownership failure");
            Invoke(m,"OnDestroy");
        }
        Console.WriteLine(nr+" checks passed");
    }
}
