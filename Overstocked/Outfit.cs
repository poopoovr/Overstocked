using System;
using System.Collections.Generic;
using System.Linq;
using GorillaNetworking;
using GorillaNetworking.Store;
using GorillaTag.CosmeticSystem;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Category = GorillaNetworking.CosmeticsController.CosmeticCategory;
using Item = GorillaNetworking.CosmeticsController.CosmeticItem;

namespace Overstocked;

internal sealed class Outfit
{
    private readonly List<AsyncOperationHandle<GameObject>> loads = new();
    private readonly List<List<Transform>> variants = new();
    private readonly Dictionary<Transform, Action> applySkin = new();
    private int frame;
    private float next;
    private bool disposed;

    public static List<CosmeticInfoV2> Resolve(Item root, Dictionary<string, Item> items)
    {
        var pieces = new List<CosmeticInfoV2>();
        var seen = new HashSet<string>();
        void Visit(string id, CosmeticSO source = null)
        {
            if (string.IsNullOrEmpty(id) || !seen.Add(id.TrimEnd('.'))) return;
            bool known = items.TryGetValue(id.TrimEnd('.'), out var item);
            CosmeticInfoV2 info = default;
            bool found = source || CosmeticsController.instance.TryGetCosmeticInfoV2(known ? item.itemName : id, out info);
            if (source) info = source.info;
            int before = pieces.Count;
            if (found && info.setCosmetics != null)
                foreach (var child in info.setCosmetics)
                    if (child) Visit(child.info.playFabID, child);
            if (known && item.bundledItems != null)
                foreach (var child in item.bundledItems) Visit(child);
            if (found && pieces.Count == before &&
                (info.hasWardrobeParts || info.hasStoreParts || info.category == Category.Fur))
                pieces.Add(info);
        }
        Visit(root.itemName);
        return pieces;
    }

    public void Display(DynamicCosmeticStand stand, List<CosmeticInfoV2> pieces)
    {
        stand.root.SetActive(true);
        stand.GorillaHeadModel.SetActive(false);
        stand.GorillaTorsoModel.SetActive(false);
        stand.GorillaTorsoPostModel.SetActive(false);
        stand.GuitarStandModel.SetActive(false);
        stand.JeweleryBoxModel.SetActive(false);
        stand.GorillaMannequinModel.SetActive(true);
        stand.AddToCartButton.gameObject.SetActive(true);
        var model = stand.DisplayHeadModel;
        model.SetStandType(HeadModel_CosmeticStand.BustType.GorillaMannequin);
        var pose = stand.GorillaMannequinModel.transform;
        var body = model.mannequin ? model.mannequin.transform : null;
        if (!body || body == pose || !body.IsChildOf(pose))
            body = pose.Find("Gorilla_Mannequin_StaticMesh");
        var origin = body ? body.position : pose.position;
        var axes = body ? body.rotation : stand.GorillaTorsoModel.transform.rotation;
        model.transform.SetPositionAndRotation(origin, axes);
        StoreController.instance.AddStandToPlayfabIDDictionary(stand);

        foreach (var group in pieces.GroupBy(p => (Category)p.category))
        {
            var choices = new List<Transform>();
            foreach (var piece in group)
            {
                bool skin = group.Key == Category.Fur;
                var parts = skin ? piece.functionalParts : piece.hasWardrobeParts ? piece.wardrobeParts : piece.storeParts;
                if (parts == null || parts.Length == 0) continue;
                var holder = new GameObject(piece.playFabID).transform;
                holder.SetParent(model.transform, false);
                holder.gameObject.SetActive(choices.Count == 0);
                choices.Add(holder);
                foreach (var part in parts)
                {
                    if (part.attachAnchors == null) continue;
                    bool left = part.attachAnchors.Any(a => a.selectSide == ECosmeticSelectSide.Left);
                    foreach (var anchor in part.attachAnchors)
                    {
                        if (left && anchor.selectSide == ECosmeticSelectSide.Right) continue;
                        if (part.prefabAssetRef == null || !part.prefabAssetRef.RuntimeKeyIsValid()) continue;
                        var op = part.prefabAssetRef.InstantiateAsync(holder);
                        loads.Add(op);
                        op.Completed += result =>
                        {
                            if (disposed || !holder || result.Status != AsyncOperationStatus.Succeeded || !result.Result) return;
                            var obj = result.Result;
                            if (skin && obj.TryGetComponent<GorillaSkinToggle>(out var toggle))
                            {
                                applySkin[holder] = () => toggle.ApplyToMannequin(model.mannequin);
                                if (holder.gameObject.activeSelf) applySkin[holder]();
                                obj.SetActive(false);
                                return;
                            }
                            obj.transform.localPosition = anchor.offset.pos;
                            obj.transform.localRotation = anchor.offset.rot;
                            obj.transform.localScale = anchor.offset.scale;
                        };
                    }
                }
            }
            if (choices.Count > 1) variants.Add(choices);
        }
        next = Time.unscaledTime + 4;
    }

    public void Tick()
    {
        if (variants.Count == 0 || Time.unscaledTime < next) return;
        next = Time.unscaledTime + 4;
        frame++;
        foreach (var choices in variants)
            for (int i = 0; i < choices.Count; i++)
            {
                var holder = choices[i];
                if (!holder) continue;
                bool show = i == frame % choices.Count;
                holder.gameObject.SetActive(show);
                if (show && applySkin.TryGetValue(holder, out var apply)) apply();
            }
    }

    public void Clear()
    {
        disposed = true;
        foreach (var load in loads)
            if (load.IsValid()) Addressables.Release(load);
        loads.Clear();
    }
}


