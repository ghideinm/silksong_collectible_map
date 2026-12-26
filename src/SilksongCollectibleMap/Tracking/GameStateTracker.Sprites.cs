using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SilksongCollectibleMap
{
    public sealed partial class GameStateTracker
    {
        private Sprite RegisterOwnedSprite(Texture2D tex, Sprite sprite, string baseName)
        {
            tex.name = baseName + "Tex";
            sprite.name = baseName + "Sprite";
            _ownedTextures.Add(tex);
            _ownedSprites.Add(sprite);
            return sprite;
        }


        private void BuildFallbackSprites()
        {
            _fallbackSprites["core"] = CreateDiamondSprite(new Color(1.00f, 0.37f, 0.49f, 1f), new Color(0.22f, 0.04f, 0.08f, 1f), "SCM_Fallback_Core");
            _fallbackSprites["relic"] = CreateHexSprite(new Color(0.73f, 0.51f, 1.00f, 1f), new Color(0.16f, 0.06f, 0.30f, 1f), "SCM_Fallback_Relic");
            _fallbackSprites["flea"] = CreateRingCircleSprite(new Color(0.29f, 0.91f, 0.60f, 1f), new Color(0.92f, 1.00f, 0.96f, 1f), new Color(0.04f, 0.24f, 0.14f, 1f), "SCM_Fallback_Flea");
            _fallbackSprites["rosary"] = CreateRingCircleSprite(new Color(1.00f, 0.58f, 0.26f, 1f), new Color(1.00f, 0.86f, 0.72f, 1f), new Color(0.28f, 0.10f, 0.02f, 1f), "SCM_Fallback_Rosary");
            _fallbackSprites["shards"] = CreateDiamondSprite(new Color(0.37f, 0.77f, 1.00f, 1f), new Color(0.06f, 0.18f, 0.28f, 1f), "SCM_Fallback_Shards");
            _fallbackSprites["quest"] = CreateDiamondSprite(new Color(1.00f, 0.88f, 0.44f, 1f), new Color(0.28f, 0.16f, 0.04f, 1f), "SCM_Fallback_Quest");
            _fallbackSprites["wish"] = CreateHexSprite(new Color(1.00f, 0.72f, 0.24f, 1f), new Color(0.28f, 0.12f, 0.02f, 1f), "SCM_Fallback_Wish");
            _fallbackSprites["fishing"] = CreateRingCircleSprite(new Color(0.24f, 0.86f, 0.96f, 1f), new Color(0.84f, 0.98f, 1.00f, 1f), new Color(0.04f, 0.20f, 0.28f, 1f), "SCM_Fallback_Fishing");
            _fallbackSprites["poi"] = CreateRingCircleSprite(new Color(0.76f, 0.88f, 1.00f, 1f), new Color(0.96f, 0.98f, 1.00f, 1f), new Color(0.10f, 0.18f, 0.28f, 1f), "SCM_Fallback_Poi");
            _fallbackSprites["marker"] = CreateDiamondSprite(new Color(0.95f, 0.78f, 0.42f, 1f), new Color(0.24f, 0.14f, 0.04f, 1f), "SCM_Fallback_Marker");

            BenchSprite = CreateRingCircleSprite(new Color(1.00f, 0.82f, 0.28f, 1f), new Color(1.00f, 0.96f, 0.82f, 1f), new Color(0.22f, 0.14f, 0.03f, 1f), "SCM_Fallback_Bench");
            _fallbackHornetSprite = CreateHornetMaskSprite();
            HornetSprite = _fallbackHornetSprite;
            CocoonSprite = CreateRingCircleSprite(new Color(0.95f, 0.96f, 1.00f, 1f), new Color(0.75f, 0.88f, 1.00f, 1f), new Color(0.10f, 0.14f, 0.24f, 1f), "SCM_Fallback_Cocoon");
        }

        public void TryLoadNativeSprites(GameMap gameMap)
        {
            if (gameMap != null && (!_nativeHornetLoaded || !_nativeBenchLoaded || !_nativeCocoonLoaded))
            {
                // Native Hornet compass icon (tk2dSprite / MeshRenderer OR SpriteRenderer fallback!)
                if (!_nativeHornetLoaded)
                {
                    try
                    {
                        var compField = GameReflection.GameMapCompassIcon;
                        if (compField?.GetValue(gameMap) is GameObject compGo && compGo != null)
                        {
                            Sprite extracted = null;
                            var tk2d = compGo.GetComponentInChildren<tk2dBaseSprite>(true);
                            if (tk2d != null)
                                extracted = ExtractTk2dSprite(tk2d);
                            if (extracted == null)
                            {
                                var sr = compGo.GetComponentInChildren<SpriteRenderer>(true);
                                if (sr != null && sr.sprite != null) extracted = sr.sprite;
                            }
                            if (extracted != null)
                            {
                                HornetSprite = extracted;
                                _nativeHornetLoaded = true;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug("读取大黄蜂罗盘图标", ex);
                    }
                }

                // Native Bench pin sprite
                if (!_nativeBenchLoaded)
                {
                    try
                    {
                        foreach (var sr in gameMap.GetComponentsInChildren<SpriteRenderer>(true))
                        {
                            if (sr == null || sr.sprite == null) continue;
                            string n = (sr.gameObject.name + "_" + sr.sprite.name).ToLowerInvariant();
                            if (n.Contains("bench") && (n.Contains("pin") || n.Contains("icon") || n.Contains("map")))
                            {
                                BenchSprite = sr.sprite;
                                _nativeBenchLoaded = true;
                                break;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug("读取原版长椅图钉", ex);
                    }
                }

                // Native Death Cocoon (Shade_Pin) sprite from GameMap/Shade Pos/Map_shade_head
                if (!_nativeCocoonLoaded)
                {
                    try
                    {
                        Transform shadeHead = gameMap.transform.Find("Shade Pos/Map_shade_head");
                        SpriteRenderer sr = shadeHead != null ? shadeHead.GetComponent<SpriteRenderer>() : null;
                        if (sr == null || sr.sprite == null)
                        {
                            Transform shadeRoot = gameMap.transform.Find("Shade Pos");
                            if (shadeRoot != null)
                            {
                                foreach (var cand in shadeRoot.GetComponentsInChildren<SpriteRenderer>(true))
                                {
                                    if (cand != null && cand.sprite != null &&
                                        cand.sprite.name.Contains("Shade", StringComparison.OrdinalIgnoreCase))
                                    {
                                        sr = cand;
                                        break;
                                    }
                                }
                            }
                        }
                        if (sr != null && sr.sprite != null)
                        {
                            CocoonSprite = sr.sprite;
                            _nativeCocoonLoaded = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug("读取原版丝茧图标", ex);
                    }
                }
            }

            if (_nativeSpritesLoaded) return;

            void RegisterSavedItem(SavedItem si)
            {
                if (si == null || string.IsNullOrEmpty(si.name)) return;
                if (!_nativeByName.ContainsKey(si.name) && !_attemptedNativeIconKeys.Contains(si.name))
                {
                    try
                    {
                        Sprite sp = si.GetPopupIcon();
                        if (sp != null) _nativeByName[si.name] = sp;
                    }
                    catch (NotImplementedException)
                    {
                        // Permanent: this SavedItem subclass never implements GetPopupIcon(), so never probe it again.
                        // (Null results are NOT cached, so items whose icons load later are still retried.)
                        _attemptedNativeIconKeys.Add(si.name);
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug($"提取物品图标({si.name})", ex);
                    }
                }
                if (!_localizedNameByKey.ContainsKey(si.name) && !_attemptedNativeNameKeys.Contains(si.name))
                {
                    try
                    {
                        string loc = si.GetPopupName();
                        if (!string.IsNullOrEmpty(loc)) _localizedNameByKey[si.name] = loc.Trim();
                    }
                    catch (NotImplementedException)
                    {
                        // Permanent: this SavedItem subclass never implements GetPopupName().
                        _attemptedNativeNameKeys.Add(si.name);
                    }
                    catch (Exception ex)
                    {
                        LogProbeDebug($"提取物品名称({si.name})", ex);
                    }
                }
            }

            try
            {
                var inst = CollectableItemManager.Instance;
                var all = inst != null ? inst.GetAllCollectables() : null;
                if (all != null) foreach (var it in all) RegisterSavedItem(it);
            }
            catch (Exception ex)
            {
                LogProbeDebug("枚举 CollectableItemManager", ex);
            }

            if (_assets.Index?.Items != null)
            {
                foreach (var it in _assets.Index.Items)
                {
                    if (string.IsNullOrEmpty(it.Name) || _nativeByName.ContainsKey(it.Name)) continue;
                    TryRegisterByLookup(() => CollectableItemManager.GetItemByName(it.Name), RegisterSavedItem);
                    TryRegisterByLookup(() => ToolItemManager.GetToolByName(it.Name), RegisterSavedItem);
                    TryRegisterByLookup(() => CollectableRelicManager.GetRelic(it.Name), RegisterSavedItem);
                }
            }

            try
            {
                var allRelics = CollectableRelicManager.GetAllRelics();
                if (allRelics != null) foreach (var r in allRelics) RegisterSavedItem(r);
            }
            catch (Exception ex)
            {
                LogProbeDebug("枚举 CollectableRelicManager", ex);
            }

            try
            {
                var allCrests = ToolItemManager.GetAllCrests();
                if (allCrests != null)
                {
                    foreach (var c in allCrests)
                    {
                        if (c == null || string.IsNullOrEmpty(c.name)) continue;
                        Sprite sp = TryGetSprite(() => c.GetPopupIcon()) ?? TryGetSprite(() => c.CrestSprite);
                        if (sp != null && !_nativeByName.ContainsKey(c.name)) _nativeByName[c.name] = sp;
                        if (!_localizedNameByKey.ContainsKey(c.name))
                        {
                            try
                            {
                                string disp = c.GetPopupName();
                                if (!string.IsNullOrEmpty(disp)) _localizedNameByKey[c.name] = disp.Trim();
                            }
                            catch
                            {
                                // Fall back to TryFormatKnownAbilityOrCrest if popup name is unavailable
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogProbeDebug("枚举 ToolItemManager.GetAllCrests", ex);
            }

            try
            {
                foreach (var si in Resources.FindObjectsOfTypeAll<SavedItem>())
                    RegisterSavedItem(si);
            }
            catch (Exception ex)
            {
                LogProbeDebug("扫描已加载 SavedItem", ex);
            }

            foreach (var rn in new[] { "Rosary_Set_Small", "Rosary_Set_Medium", "Rosary_Set_Frayed", "Rosary_Set_Large" })
                if (_nativeByName.TryGetValue(rn, out var sp)) { _nativeByCat["rosary"] = sp; break; }

            foreach (var sn in new[] { "Great Shard", "Shard Pouch" })
                if (_nativeByName.TryGetValue(sn, out var sp)) { _nativeByCat["shards"] = sp; break; }

            foreach (var cn in new[] { "Mask Shard", "Spool Fragment", "Pale Oil", "Craftmetal" })
                if (_nativeByName.TryGetValue(cn, out var sp)) { _nativeByCat["core"] = sp; break; }

            foreach (var rel in new[] { "Bone Scroll", "Psalm Cylinder", "Rune Harp", "Mossberry" })
                if (_nativeByName.TryGetValue(rel, out var sp)) { _nativeByCat["relic"] = sp; break; }

            if (gameMap != null && !_nativeByCat.ContainsKey("flea"))
            {
                try
                {
                    var fleaField = GameReflection.GameMapFleaPinParents;
                    if (fleaField?.GetValue(gameMap) is IEnumerable parents)
                    {
                        foreach (var p in parents)
                        {
                            GameObject pgo = p as GameObject ?? (p as Component)?.gameObject;
                            if (pgo == null) continue;
                            foreach (var sr in pgo.GetComponentsInChildren<SpriteRenderer>(true))
                            {
                                if (sr != null && sr.sprite != null)
                                {
                                    _nativeByCat["flea"] = sr.sprite;
                                    break;
                                }
                            }
                            if (_nativeByCat.ContainsKey("flea")) break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogProbeDebug("读取跳蚤图钉图标", ex);
                }
            }

            if (_nativeByName.Count > 0)
                _nativeSpritesLoaded = true;
        }

        private void TryRegisterByLookup(Func<SavedItem> lookup, Action<SavedItem> register)
        {
            try
            {
                register(lookup());
            }
            catch (Exception ex)
            {
                LogProbeDebug("按名称查找 SavedItem", ex);
            }
        }

        private Sprite TryGetSprite(Func<Sprite> getter)
        {
            try
            {
                return getter();
            }
            catch (Exception ex)
            {
                LogProbeDebug("读取纹章图标", ex);
                return null;
            }
        }

        private Sprite ExtractTk2dSprite(tk2dBaseSprite tk)
        {
            var def = tk?.GetCurrentSpriteDef();
            if (def == null || def.uvs == null || def.uvs.Length < 4) return null;
            var mat = def.materialInst != null ? def.materialInst : def.material;
            if (mat == null || !(mat.mainTexture is Texture2D atlas) || atlas == null) return null;

            // Determine UV bounding box and output pixel dimensions from tk2dSpriteDefinition
            float minU = 1f, maxU = 0f, minV = 1f, maxV = 0f;
            for (int i = 0; i < 4; i++)
            {
                Vector2 uv = def.uvs[i];
                if (uv.x < minU) minU = uv.x;
                if (uv.x > maxU) maxU = uv.x;
                if (uv.y < minV) minV = uv.y;
                if (uv.y > maxV) maxV = uv.y;
            }
            int srcW = Mathf.Clamp(Mathf.RoundToInt((maxU - minU) * atlas.width), 4, 256);
            int srcH = Mathf.Clamp(Mathf.RoundToInt((maxV - minV) * atlas.height), 4, 256);

            // Blit ONLY the sprite's UV sub-rectangle into a tiny readable Texture2D (works on non-readable GPU atlases!)
            var rt = RenderTexture.GetTemporary(srcW, srcH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            var prev = RenderTexture.active;
            Texture2D rawTex = null;
            try
            {
                Graphics.Blit(atlas, rt, new Vector2(maxU - minU, maxV - minV), new Vector2(minU, minV));
                RenderTexture.active = rt;
                rawTex = new Texture2D(srcW, srcH, TextureFormat.RGBA32, false);
                rawTex.ReadPixels(new Rect(0, 0, srcW, srcH), 0, 0, false);
                rawTex.Apply(false, false);
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }

            // Remap pixels using the exact 4-corner (positions -> uvs) mapping so 90-degree rotated tk2d atlases come out perfectly upright!
            Vector3[] pos = def.positions;
            Vector2[] uvs = def.uvs;
            bool rotated = def.flipped != tk2dSpriteDefinition.FlipMode.None;
            int outW = rotated ? srcH : srcW;
            int outH = rotated ? srcW : srcH;

            // Identify BL(0), BR(1), TL(2), TR(3) in local sprite space
            int iBL = 0, iBR = 1, iTL = 2, iTR = 3;
            if (pos != null && pos.Length >= 4)
            {
                float cx = (pos[0].x + pos[1].x + pos[2].x + pos[3].x) * 0.25f;
                float cy = (pos[0].y + pos[1].y + pos[2].y + pos[3].y) * 0.25f;
                for (int i = 0; i < 4; i++)
                {
                    bool right = pos[i].x >= cx;
                    bool top = pos[i].y >= cy;
                    if (!right && !top) iBL = i;
                    else if (right && !top) iBR = i;
                    else if (!right && top) iTL = i;
                    else iTR = i;
                }
            }

            float uSpan = Mathf.Max(1e-5f, maxU - minU);
            float vSpan = Mathf.Max(1e-5f, maxV - minV);
            Vector2 NormUv(Vector2 uv) => new Vector2((uv.x - minU) / uSpan, (uv.y - minV) / vSpan);
            Vector2 nBL = NormUv(uvs[iBL]);
            Vector2 nBR = NormUv(uvs[iBR]);
            Vector2 nTL = NormUv(uvs[iTL]);
            Vector2 nTR = NormUv(uvs[iTR]);

            var outTex = new Texture2D(outW, outH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color32[] srcPx = rawTex.GetPixels32();
            Color32[] dstPx = new Color32[outW * outH];
            for (int y = 0; y < outH; y++)
            {
                float ty = outH > 1 ? (float)y / (outH - 1) : 0.5f;
                for (int x = 0; x < outW; x++)
                {
                    float tx = outW > 1 ? (float)x / (outW - 1) : 0.5f;
                    Vector2 bot = Vector2.Lerp(nBL, nBR, tx);
                    Vector2 top = Vector2.Lerp(nTL, nTR, tx);
                    Vector2 nuv = Vector2.Lerp(bot, top, ty);
                    int sx = Mathf.Clamp(Mathf.RoundToInt(nuv.x * (srcW - 1)), 0, srcW - 1);
                    int sy = Mathf.Clamp(Mathf.RoundToInt(nuv.y * (srcH - 1)), 0, srcH - 1);
                    dstPx[y * outW + x] = srcPx[sy * srcW + sx];
                }
            }
            outTex.SetPixels32(dstPx);
            outTex.Apply(false, true);
            UnityEngine.Object.Destroy(rawTex);

            return RegisterOwnedSprite(outTex, Sprite.Create(outTex, new Rect(0, 0, outW, outH), new Vector2(0.5f, 0.5f), 100f), "SCM_Tk2dHornet");
        }

        public Sprite GetCategoryIconSprite(string cat)
        {
            if (!string.IsNullOrEmpty(cat) && _nativeByCat.TryGetValue(cat, out var sp) && sp != null)
                return sp;
            if (!string.IsNullOrEmpty(cat) && _fallbackSprites.TryGetValue(cat, out var fb))
                return fb;
            return _fallbackSprites["core"];
        }

        public Sprite ResolveCollectibleSprite(ItemRecord item, bool useNative)
        {
            if (useNative)
            {
                if (!string.IsNullOrEmpty(item.Name) && _nativeByName.TryGetValue(item.Name, out var exact))
                    return exact;
                if (!string.IsNullOrEmpty(item.Cat) && _nativeByCat.TryGetValue(item.Cat, out var catSp))
                    return catSp;
            }
            if (_fallbackSprites.TryGetValue(item.Cat ?? "", out var fb)) return fb;
            return _fallbackSprites["core"];
        }


        // --- Procedural 32x32 fallback sprites ---
        private Sprite CreateHornetMaskSprite()
        {
            // Crisp 32x32 Silksong-style white horned Hornet mask with dark ink outline & eyes
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            Color white = new Color(0.98f, 0.97f, 0.95f, 1f);
            Color ink = new Color(0.06f, 0.06f, 0.08f, 1f);
            Color crimson = new Color(0.82f, 0.14f, 0.20f, 1f);

            bool InsideMask(float x, float y)
            {
                // Normalized coords: x in [-1,1], y in [-1,1] (y=+1 top horns, y=-1 chin)
                float ax = Mathf.Abs(x);
                // Lower head oval (chin to cheeks)
                if (y <= 0.15f)
                {
                    float rx = 0.62f * Mathf.Clamp01((y + 0.88f) / 0.95f);
                    rx = Mathf.Pow(Mathf.Max(0f, rx), 0.65f) * 0.66f;
                    return y >= -0.84f && ax <= rx;
                }
                // Upper curved twin horns sweeping up & slightly inward at tips
                float t = (y - 0.15f) / 0.80f; // 0..1
                if (t > 1f) return false;
                float outerX = Mathf.Lerp(0.66f, 0.30f, Mathf.Pow(t, 1.15f));
                float innerX = Mathf.Lerp(0.00f, 0.14f, Mathf.Pow(t, 0.55f));
                if (t < 0.18f) innerX = 0f;
                return ax <= outerX && ax >= innerX;
            }

            bool InsideEye(float x, float y)
            {
                float ex = Mathf.Abs(x) - 0.25f;
                float ey = y + 0.22f;
                // Slanted oval eyes
                float rx = ex * 0.90f - ey * 0.35f;
                float ry = ex * 0.35f + ey * 0.90f;
                return (rx * rx) / (0.11f * 0.11f) + (ry * ry) / (0.20f * 0.20f) <= 1f;
            }

            bool InsideCloak(float x, float y)
            {
                return y >= -0.96f && y <= -0.68f && Mathf.Abs(x) <= 0.38f;
            }

            for (int py = 0; py < S; py++)
                for (int px = 0; px < S; px++)
                {
                    float x = (px - 15.5f) / 14.0f;
                    float y = (py - 15.5f) / 14.0f;
                    bool m = InsideMask(x, y);
                    if (m)
                    {
                        tex.SetPixel(px, py, InsideEye(x, y) ? ink : white);
                    }
                    else
                    {
                        // 1.5px dark ink outline around mask
                        bool near = false;
                        for (int dy = -2; dy <= 2 && !near; dy++)
                            for (int dx = -2; dx <= 2 && !near; dx++)
                            {
                                if (dx * dx + dy * dy > 5) continue;
                                if (InsideMask(x + dx / 14.0f, y + dy / 14.0f)) near = true;
                            }
                        if (near) tex.SetPixel(px, py, ink);
                        else if (InsideCloak(x, y)) tex.SetPixel(px, py, crimson);
                        else tex.SetPixel(px, py, Color.clear);
                    }
                }
            tex.Apply();
            return RegisterOwnedSprite(tex, Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f), "SCM_Fallback_Hornet");
        }

        private Sprite CreateDiamondSprite(Color fill, Color border, string baseName)
        {
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Mathf.Abs(x - half) + Mathf.Abs(y - half);
                    if (d <= 10.5f) tex.SetPixel(x, y, fill);
                    else if (d <= 14.0f) tex.SetPixel(x, y, border);
                    else tex.SetPixel(x, y, Color.clear);
                }
            tex.Apply();
            return RegisterOwnedSprite(tex, Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f), baseName);
        }

        private Sprite CreateHexSprite(Color fill, Color border, string baseName)
        {
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float ax = Mathf.Abs(x - half), ay = Mathf.Abs(y - half);
                    float d = Mathf.Max(ay, ax * 0.866f + ay * 0.5f);
                    if (d <= 10.0f) tex.SetPixel(x, y, fill);
                    else if (d <= 13.0f) tex.SetPixel(x, y, border);
                    else tex.SetPixel(x, y, Color.clear);
                }
            tex.Apply();
            return RegisterOwnedSprite(tex, Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f), baseName);
        }

        private Sprite CreateRingCircleSprite(Color fill, Color center, Color border, string baseName)
        {
            const int S = 32;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = x - half, dy = y - half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r <= 4.5f) tex.SetPixel(x, y, center);
                    else if (r <= 10.2f) tex.SetPixel(x, y, fill);
                    else if (r <= 13.5f) tex.SetPixel(x, y, border);
                    else tex.SetPixel(x, y, Color.clear);
                }
            tex.Apply();
            return RegisterOwnedSprite(tex, Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f), baseName);
        }
    }
}
