#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MixMaster.Core;
using UnityEditor;
using UnityEngine;

namespace MixMaster.EditorTools
{
    public static class SkillExcelImporter
    {
        public const string DefaultPath="Assets/DataCSV/スキル.xlsx";
        private const string CatalogPath="Assets/Resources/Skills/SkillCatalog.asset";
        [MenuItem("MixMaster/スキル/Excel・CSVを選んで取り込む")]
        public static void SelectFile()
        {
            string path=EditorUtility.OpenFilePanel("スキル定義の取り込み",Application.dataPath,"");
            if(!string.IsNullOrEmpty(path))Import(path,true);
        }
        [MenuItem("MixMaster/スキル/既定のスキル表を取り込む")]
        public static void ImportDefault()
        {
            string path=File.Exists(DefaultPath)?DefaultPath:"Assets/DataCSV/スキル.csv";
            Import(path,true);
        }
        public static void Import(string path,bool dialog)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("再生を停止してから取り込んでください。");
            var temporary=new List<SkillSO>();
            string phase = "CSV検証";
            try
            {
                var rows=SkillTableReader.Read(path);var ids=new HashSet<string>();
                for(int i=0;i<rows.Count;i++)
                {
                    try{var s=Parse(rows[i]);temporary.Add(s);if(!ids.Add(s.skillId))throw new InvalidDataException("IDが重複しています: "+s.skillId);}
                    catch(Exception e){throw new InvalidDataException("データ行 "+(i+2)+": "+e.Message,e);}
                }
                if(temporary.Count==0)throw new InvalidDataException("データがないため更新しません。");
                phase = "既存スキルの確認";
                var existing=new Dictionary<string,SkillSO>();
                var existingPaths=new Dictionary<string,string>();
                foreach(string guid in AssetDatabase.FindAssets("t:SkillSO"))
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                    var skill = AssetDatabase.LoadAssetAtPath<SkillSO>(assetPath);
                    if (skill == null || string.IsNullOrEmpty(skill.skillId)) continue;
                    string logicalId = skill.skillId;
                    if (skill.distribution == SkillDistribution.MonsterGeneric && SkillIdRules.IsLegacyGenericId(logicalId))
                    {
                        // A failed prior import may have moved the file while leaving its serialized ID unchanged.
                        string expanded = SkillIdRules.ExpandLegacyGenericId(logicalId);
                        if (assetPath == SkillAssetPath(expanded)) logicalId = expanded;
                    }
                    if (existing.ContainsKey(logicalId))
                        throw new InvalidDataException("既存アセットのIDが重複: " + logicalId);
                    existing.Add(logicalId, skill);
                    existingPaths.Add(logicalId, assetPath);
                }
                bool installDistribution = rows.Any(row => On(row, "既存一覧を置換"));
                if (installDistribution &&
                    (!temporary.Any(s => s.distribution == SkillDistribution.MonsterSignature) ||
                     temporary.Count(s => s.distribution == SkillDistribution.MonsterGeneric) < 2))
                    throw new InvalidDataException("置換する表には固有スキルと汎用スキル2種以上が必要です。");

                // Validate the full ID transition and all projectiles before changing assets.
                var genericIdMoves = PrepareGenericIdMoves(temporary, existing);
                phase = "発射物の検証";
                var projectiles=SkillProjectilePrefabBuilder.Prepare(temporary,rows);
                SkillProjectilePrefabBuilder.EnsureAssetFolder("Assets/Data/Skills");
                SkillProjectilePrefabBuilder.EnsureAssetFolder("Assets/Resources/Skills");
                phase = "汎用スキルIDの移行";
                MoveGenericAssets(genericIdMoves);
                foreach (var move in genericIdMoves)
                {
                    if (existing.TryGetValue(move.oldId, out var old) && ReferenceEquals(old, move.asset))
                        existingPaths.Remove(move.oldId);
                    existingPaths[move.newId] = SkillAssetPath(move.newId);
                }
                phase = "発射物Prefabの保存";
                SkillProjectilePrefabBuilder.SaveAll(projectiles);
                phase = "スキル一覧の読み込み";
                var catalog=AssetDatabase.LoadAssetAtPath<SkillCatalogSO>(CatalogPath);
                if(catalog==null){catalog=ScriptableObject.CreateInstance<SkillCatalogSO>();AssetDatabase.CreateAsset(catalog,CatalogPath);}
                Undo.RecordObject(catalog,"スキル表取り込み");
                var catalogEntries = new HashSet<SkillSO>(catalog.skills);
                for (int i = 0; i < temporary.Count; i++)
                {
                    var incoming = temporary[i];
                    if (incoming == null)
                        throw new InvalidOperationException("一時スキルが保存前に失われました。データ行: " + (i + 2));
                    var sourceRow = rows[i];
                    phase = "スキルID " + incoming.skillId + " の保存";
                    SkillSO target;
                    if (existingPaths.TryGetValue(incoming.skillId, out string targetPath))
                    {
                        target = AssetDatabase.LoadAssetAtPath<SkillSO>(targetPath);
                        if (target == null) throw new IOException("既存スキルを読み込めません: " + targetPath);
                        Undo.RecordObject(target,"スキル更新");
                        if(!installDistribution && string.IsNullOrWhiteSpace(Cell(sourceRow,"画像パス")))incoming.icon=target.icon;
                        if(!installDistribution && string.IsNullOrWhiteSpace(Cell(sourceRow,"演出パス")))incoming.effectPrefab=target.effectPrefab;
                        CopyImportedSkill(incoming, target);EditorUtility.SetDirty(target);
                    }
                    else
                    {
                        target = ScriptableObject.CreateInstance<SkillSO>();
                        try
                        {
                            CopyImportedSkill(incoming, target);
                            AssetDatabase.CreateAsset(target, SkillAssetPath(incoming.skillId));
                        }
                        catch
                        {
                            if (target != null && !AssetDatabase.Contains(target))
                                UnityEngine.Object.DestroyImmediate(target);
                            throw;
                        }
                    }
                    if(catalogEntries.Add(target))catalog.skills.Add(target);
                }
                phase = "スキル一覧の保存";
                if (installDistribution)
                {
                    catalog.skills.RemoveAll(s => s == null || !ids.Contains(s.skillId));
                    catalog.humanSkills.RemoveAll(s => s == null || !ids.Contains(s.skillId) ||
                        s.distribution != SkillDistribution.MonsterGeneric);
                    if (catalog.humanSkills.Count == 0)
                        catalog.humanSkills.AddRange(catalog.skills.Where(s => s.distribution == SkillDistribution.MonsterGeneric)
                            .Take(24));
                }
                else if(catalog.humanSkills.Count==0)
                    catalog.humanSkills.AddRange(catalog.skills.Where(s=>s!=null&&s.executable));
                catalog.InvalidateIndex();
                EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssets();
                Debug.Log("[SkillExcelImporter] スキル "+temporary.Count+"件、発射物Prefab "+projectiles.Count+"件の素材・色・動作を更新しました。");
                if(dialog)EditorUtility.DisplayDialog("スキル取り込み",temporary.Count+"件を取り込みました。\n発射物Prefab "+projectiles.Count+"件を生成・更新し、自動で紐付けました。","OK");
            }
            catch (Exception e)
            {
                Debug.LogError("[SkillExcelImporter] " + phase + "\n" + e);
                if (dialog) EditorUtility.DisplayDialog("スキル取り込み失敗", phase + "\n" + e.Message, "OK");
                else throw;
            }
            finally
            {
                foreach (var s in temporary)
                    if (s != null) UnityEngine.Object.DestroyImmediate(s);
            }
        }

        private static string SkillAssetPath(string id) => "Assets/Data/Skills/Skill_" + id + ".asset";

        private static void CopyImportedSkill(SkillSO source, SkillSO target)
        {
            // The temporary source has a lifetime flag that must never persist into generated assets.
            var targetFlags = target.hideFlags;
            try { EditorUtility.CopySerialized(source, target); }
            finally { target.hideFlags = targetFlags; }
        }

        private sealed class GenericIdMove
        {
            public string oldId, newId;
            public SkillSO asset;
            public readonly List<(string from, string to)> paths = new List<(string from, string to)>();
        }

        private static List<GenericIdMove> PrepareGenericIdMoves(List<SkillSO> incoming, Dictionary<string,SkillSO> existing)
        {
            var oldAssets = existing.Values.Where(s => s.distribution == SkillDistribution.MonsterGeneric &&
                SkillIdRules.IsLegacyGenericId(s.skillId)).ToList();
            var incomingExpanded = incoming.Where(s => s.distribution == SkillDistribution.MonsterGeneric &&
                SkillIdRules.IsExpandedGenericId(s.skillId)).ToDictionary(s => s.skillId);
            bool hasExpanded = existing.Any(entry => entry.Value.distribution == SkillDistribution.MonsterGeneric &&
                SkillIdRules.IsExpandedGenericId(entry.Key));
            bool hasLegacyRows = incoming.Any(s => s.distribution == SkillDistribution.MonsterGeneric &&
                SkillIdRules.IsLegacyGenericId(s.skillId));
            bool hasNewOverlap = incoming.Any(s => s.distribution != SkillDistribution.MonsterGeneric &&
                SkillIdRules.IsLegacyGenericId(s.skillId));
            if (hasLegacyRows && (hasExpanded || incomingExpanded.Count != 0 || hasNewOverlap))
                throw new InvalidDataException("旧汎用IDと新しいIDの表を混在できません。汎用ID 100000～101999の最新版を使用してください。");
            if ((oldAssets.Count != 0 && (incomingExpanded.Count != 0 || hasNewOverlap) ||
                hasNewOverlap && !hasExpanded) && incomingExpanded.Count != SkillIdRules.GenericCount)
                throw new InvalidDataException("汎用IDの移行には100000～101999の全スキルを含む最新版の表が必要です。");

            var moves = new List<GenericIdMove>();
            if (incomingExpanded.Count == 0) return moves;
            foreach (var asset in oldAssets)
            {
                string newId = SkillIdRules.ExpandLegacyGenericId(asset.skillId);
                if (existing.TryGetValue(newId, out var other) && !ReferenceEquals(other, asset))
                    throw new InvalidDataException("新旧の汎用スキルアセットが両方あります。既存の参照を守るため取り込みを停止しました: " + asset.skillId + " → " + newId);
                var move = new GenericIdMove { oldId = asset.skillId, newId = newId, asset = asset };
                AddValidatedMove(move, AssetDatabase.GetAssetPath(asset), SkillAssetPath(newId));
                string oldPrefabPath = SkillProjectilePrefabBuilder.OutputFolder + "/" + move.oldId + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(oldPrefabPath) != null)
                    AddValidatedMove(move, oldPrefabPath, SkillProjectilePrefabBuilder.OutputFolder + "/" + newId + ".prefab");
                moves.Add(move);
            }
            return moves;
        }

        private static void AddValidatedMove(GenericIdMove move, string from, string to)
        {
            if (from == to) return; // Can happen when retrying after a prefab write error.
            string error = AssetDatabase.ValidateMoveAsset(from, to);
            if (!string.IsNullOrEmpty(error)) throw new InvalidDataException("スキルの移動先が使えません: " + to + " / " + error);
            move.paths.Add((from, to));
        }

        private static void MoveGenericAssets(List<GenericIdMove> moves)
        {
            if (moves.Count == 0) return;
            var completed = new List<(string from, string to)>();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var move in moves)
                    foreach (var path in move.paths)
                    {
                        string error = AssetDatabase.MoveAsset(path.from, path.to);
                        if (!string.IsNullOrEmpty(error))
                            throw new IOException("汎用スキルのID移行に失敗: " + path.from + " → " + path.to + " / " + error);
                        completed.Add(path);
                    }
            }
            catch
            {
                for (int i = completed.Count - 1; i >= 0; i--)
                {
                    var path = completed[i];
                    string error = AssetDatabase.MoveAsset(path.to, path.from);
                    if (!string.IsNullOrEmpty(error)) Debug.LogError("[SkillExcelImporter] 移動の復元に失敗: " + path.to + " / " + error);
                }
                throw;
            }
            finally { AssetDatabase.StopAssetEditing(); }
        }

        private static string Cell(Dictionary<string,string> r,string key,bool required=false)
        {
            if(r.TryGetValue(key,out string v)&&!string.IsNullOrWhiteSpace(v))return v.Trim();
            if(required)throw new InvalidDataException("必須列・値がありません: "+key);return "";
        }
        private static double Number(Dictionary<string,string> r,string key,double fallback=0)
        {
            string value=Cell(r,key);if(value=="")return fallback;
            if(!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||double.IsNaN(n)||double.IsInfinity(n)||n<0||n>float.MaxValue)throw new InvalidDataException(key+"は0以上の有限数で指定してください。");return n;
        }
        private static long Integer(Dictionary<string,string> r,string key,long fallback=0)
        {
            string v=Cell(r,key);if(v=="")return fallback;
            if(!decimal.TryParse(v,NumberStyles.Float,CultureInfo.InvariantCulture,out decimal n)||n<0||n>long.MaxValue||n!=decimal.Truncate(n))throw new InvalidDataException(key+"は0以上の整数で指定してください。");return (long)n;
        }
        private static int Int(Dictionary<string,string> r,string key,int fallback=0){long n=Integer(r,key,fallback);if(n>int.MaxValue)throw new InvalidDataException(key+"が大きすぎます。");return (int)n;}
        private static T Pick<T>(Dictionary<string,string> r,string key,string[] names,bool optional=false)where T:struct
        {
            string v=Cell(r,key,!optional);if(v==""&&optional)return default;
            int i=Array.IndexOf(names,v);if(i<0)throw new InvalidDataException(key+"の選択肢が不正: "+v);return (T)Enum.ToObject(typeof(T),i);
        }
        private static bool On(Dictionary<string,string> r,string key){string v=Cell(r,key);if(v=="有効"||v=="true"||v=="TRUE"||v=="1")return true;if(v=="無効"||v=="false"||v=="FALSE"||v=="0"||v=="")return false;throw new InvalidDataException(key+"は有効／無効です。");}
        public static SkillSO Parse(Dictionary<string,string> r)
        {
            var s=ScriptableObject.CreateInstance<SkillSO>();
            // Unity's asset GC does not root objects only referenced by the managed stack.
            s.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            try
            {
                string id=Cell(r,"ID",true);
                if(!decimal.TryParse(id,NumberStyles.Float,CultureInfo.InvariantCulture,out decimal idNumber)||idNumber<1||idNumber!=decimal.Truncate(idNumber))throw new InvalidDataException("IDは正の整数にしてください。");
                s.skillId=idNumber.ToString("0",CultureInfo.InvariantCulture);s.name="Skill_"+s.skillId;
                s.displayName=Cell(r,"名前",true);s.description=Cell(r,"説明");
                s.requiredLevel=Int(r,"必要レベル",1);if(s.requiredLevel<1)throw new InvalidDataException("必要レベルは1以上です。");
                s.skillPointCost=Int(r,"習得ポイント",1);
                s.distribution = Pick<SkillDistribution>(r,"配布区分",new[]{"指定なし","固有","汎用"},true);
                s.category=Pick<SkillCategory>(r,"スキル種別",new[]{"アクティブ","パッシブ"},true);
                if(s.category==SkillCategory.Passive)
                {
                    var list=new List<SkillPassive>();
                    for(int n=1;n<=3;n++)
                    {
                        string key="パッシブ"+n+"_";
                        var type=Pick<SkillPassiveType>(r,key+"効果",PassiveNames,true);
                        if(type==SkillPassiveType.None)continue;
                        double amount=Number(r,key+"効果量");
                        if((type==SkillPassiveType.WeaponCount||type==SkillPassiveType.TitleRolls)&&(amount!=Math.Floor(amount)||amount>1000))throw new InvalidDataException(key+"回数は0～1000の整数です。");
                        if (type == SkillPassiveType.KillMaterialFlat && (amount != Math.Floor(amount) || amount > 5))
                            throw new InvalidDataException(key + "とどめ時の素材追加は1～5の整数で指定してください。");
                        if (type >= SkillPassiveType.ElementPierce && type != SkillPassiveType.KillMaterialFlat &&
                            (double.IsNaN(amount) || double.IsInfinity(amount) || amount > 100d))
                            throw new InvalidDataException(key + "固有パッシブの割合は0より大きく100以下で指定してください。");
                        if (type == SkillPassiveType.FarmExperience && amount != Math.Floor(amount))
                            throw new InvalidDataException(key + "ファーム経験値率は整数のポイントで指定してください。");
                        if(type!=SkillPassiveType.Melee&&type!=SkillPassiveType.Ranged&&amount<=0)throw new InvalidDataException(key+"効果量は0より大きい値です。");
                        list.Add(new SkillPassive{type=type,amount=amount});
                    }
                    if(list.Count==0)throw new InvalidDataException("パッシブ効果を1つ以上指定してください。");
                    s.passives=list.ToArray();
                    string passiveIcon=Cell(r,"画像パス");
                    if(passiveIcon!=""){s.icon=AssetDatabase.LoadAssetAtPath<Sprite>(passiveIcon);if(s.icon==null)throw new InvalidDataException("画像パスが不正: "+passiveIcon);}
                    s.executable=true;return s;
                }
                s.spawnPosition=Pick<SkillSpawnPosition>(r,"生成位置",new[]{"使用者","対象"},true);
                s.followTarget=Pick<SkillFollowTarget>(r,"追従先",new[]{"追従なし","使用者","対象"},true);
                s.effectTiming=Pick<SkillEffectTiming>(r,"効果発生タイミング",new[]{"命中時","生成時","一定間隔"},true);
                s.effectInterval=(float)Number(r,"効果間隔秒",1);
                s.fitSpriteToArea=Cell(r,"発射物_範囲に表示を合わせる")==""||On(r,"発射物_範囲に表示を合わせる");
                s.burstVisualDuration=(float)Number(r,"発射物_爆発拡大秒",.35);
                s.burstVisualStartScale=(float)Number(r,"発射物_爆発開始倍率",.1);
                if(s.burstVisualDuration<.02f||s.burstVisualStartScale<=0||s.burstVisualStartScale>1)throw new InvalidDataException("爆発拡大秒は0.02以上、開始倍率は0より大きく1以下です。");
                if(s.effectTiming==SkillEffectTiming.Interval&&s.effectInterval<.02f)throw new InvalidDataException("効果間隔秒は0.02以上です。");
                s.mpCost=Integer(r,r.ContainsKey("消費MP")?"消費MP":"消費魔力");
                s.cooldown=(float)Number(r,"再使用時間秒");s.castTime=(float)Number(r,"詠唱時間秒");s.globalCooldown=(float)Number(r,"共通待機時間秒",0.2);
                s.range=(float)Number(r,"射程");s.radius=(float)Number(r,"範囲半径");s.hitLimit=Int(r,"命中上限",1);
                string target=Cell(r,"対象",true);
                var targetMap=new Dictionary<string,SkillTargetType>{{"自身",SkillTargetType.Self},{"敵一体",SkillTargetType.SingleEnemy},{"味方一体",SkillTargetType.SingleAlly},{"自身中心",SkillTargetType.AreaAroundSelf},{"敵中心",SkillTargetType.AreaAroundTarget}};
                if(!targetMap.TryGetValue(target,out s.targetType))throw new InvalidDataException("対象の選択肢が不正です。");
                s.effect=Pick<SkillBaseEffect>(r,"基本効果",new[]{"ダメージ","回復","なし"});
                s.powerSource=Pick<SkillPowerSource>(r,"参照能力",new[]{"なし","攻撃力","魔法攻撃力","最大体力"});
                s.application=Pick<SkillApplication>(r,"適用先",new[]{"選択対象","自身","範囲内の敵","範囲内の味方"});
                s.powerMultiplier=(float)Number(r,"倍率");s.flatPower=Integer(r,"固定値");s.canCritical=On(r,"会心有効");
                string element=Cell(r,"属性",true);s.useOwnerElement=element=="使用者と同じ";
                if(!s.useOwnerElement)s.overrideElement=Pick<ElementType>(r,"属性",new[]{"無属性","火","水","風","雷","光","闇"});
                string delivery=Cell(r,"発動形式",true);if(delivery!="即時"&&delivery!="発射物")throw new InvalidDataException("発動形式は即時／発射物です。");s.projectile=delivery=="発射物";
                s.projectileSpeed=s.projectile?(float)Number(r,r.ContainsKey("発射物速度入力")?"発射物速度入力":"発射物速度"):0;
                s.projectileLifetime=s.projectile?(float)Number(r,r.ContainsKey("発射物寿命入力秒")?"発射物寿命入力秒":"発射物寿命秒"):0;
                s.homing=s.projectile&&On(r,r.ContainsKey("追尾入力")?"追尾入力":"追尾");
                s.useProjectileMotionOverrides=true;
                var motion=new List<ProjectileMotionOverride>();
                string homingKey=r.ContainsKey("追尾入力")?"追尾入力":"追尾";
                if(!string.IsNullOrWhiteSpace(Cell(r,homingKey)))motion.Add(new ProjectileMotionOverride{option=ProjectileMotionOption.Homing,value=s.homing?1:0});
                string[] motionColumns={"発射物_貫通","発射物_回転","発射物_回転速度","発射物_蛇行","発射物_蛇行幅","発射物_蛇行回数","発射物_加速","発射物_加速度","発射物_最高速度","発射物_命中半径"};
                ProjectileMotionOption[] motionOptions={ProjectileMotionOption.Piercing,ProjectileMotionOption.Spin,ProjectileMotionOption.SpinSpeed,ProjectileMotionOption.Wave,ProjectileMotionOption.WaveWidth,ProjectileMotionOption.WaveFrequency,ProjectileMotionOption.Accelerate,ProjectileMotionOption.Acceleration,ProjectileMotionOption.MaximumSpeed,ProjectileMotionOption.HitRadius};
                for(int i=0;i<motionColumns.Length;i++)
                {
                    string value=Cell(r,motionColumns[i]);if(value=="")continue;
                    float number;
                    if(i==0||i==1||i==3||i==6)number=On(r,motionColumns[i])?1:0;
                    else if(!float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out number)||float.IsNaN(number)||float.IsInfinity(number)||Math.Abs(number)>1000000)throw new InvalidDataException(motionColumns[i]+"は有限の数値を指定してください。");
                    if((i==4||i==5)&&number<0)throw new InvalidDataException(motionColumns[i]+"は0以上です。");
                    if((i==8||i==9)&&number<=0)throw new InvalidDataException(motionColumns[i]+"は0より大きい値です。");
                    motion.Add(new ProjectileMotionOverride{option=motionOptions[i],value=number});
                }
                s.projectileMotionOverrides=motion.ToArray();
                ParseAdvancedMotion(r,motion);
                if(Cell(r,"追従先")!="")motion.Add(new ProjectileMotionOverride{option=ProjectileMotionOption.FollowOwner,value=0});
                s.projectileMotionOverrides=motion.ToArray();
                if(s.projectile&&(s.projectileSpeed<=0||s.projectileLifetime<=0))throw new InvalidDataException("発射物の速度・寿命は0より大きい値です。");
                if(s.effect==SkillBaseEffect.Damage&&(s.powerSource!=SkillPowerSource.Attack&&s.powerSource!=SkillPowerSource.Magic))throw new InvalidDataException("ダメージの参照能力は攻撃力／魔法攻撃力です。");
                if(s.effect==SkillBaseEffect.Heal&&s.powerSource==SkillPowerSource.Attack)throw new InvalidDataException("回復には攻撃力を使えません。");
                bool allies=s.targetType==SkillTargetType.SingleAlly||s.targetType==SkillTargetType.Self;
                if(s.application==SkillApplication.SelectedTarget && ((s.effect==SkillBaseEffect.Damage&&allies)||(s.effect==SkillBaseEffect.Heal&&!allies)))throw new InvalidDataException("基本効果と対象の敵味方が一致しません。");
                if((s.application==SkillApplication.EnemiesInArea||s.application==SkillApplication.AlliesInArea)&&s.radius<=0)throw new InvalidDataException("範囲効果には正の範囲半径が必要です。");
                var effects=new List<SkillAffix>();
                for(int n=1;n<=3;n++)
                {
                    string p="追加効果"+n+"_";var e=new SkillAffix();
                    e.type=Pick<SkillAffixType>(r,p+"種別",new[]{"なし","バフ","デバフ","状態異常"},true);if(e.type==SkillAffixType.None)continue;
                    e.stat=Pick<SkillStat>(r,p+"対象能力",new[]{"なし","攻撃力","魔法攻撃力","防御力","魔法防御力","移動速度","攻撃速度","攻撃範囲"});
                    e.change=Pick<SkillChange>(r,p+"変化方式",new[]{"なし","割合変化","固定値変化","固定ダメージ","最大体力割合"});
                    e.amount=Number(r,p+"効果量");e.duration=(float)Number(r,p+"持続秒");e.chance=(float)Number(r,p+"付与確率％");
                    e.ailment=Pick<SkillAilment>(r,p+"状態異常",new[]{"なし","毒","火傷","凍結","麻痺","睡眠","沈黙","暗闇","混乱"});
                    e.interval=(float)Number(r,p+"継続間隔秒");e.stacking=Pick<SkillStacking>(r,p+"重複方式",new[]{"時間更新","重ね掛け","無視"});e.stackLimit=Int(r,p+"重複上限",1);
                    if(e.duration<=0||e.chance>100||e.stackLimit<1)throw new InvalidDataException(p+"持続秒・確率・重複上限を確認してください。");
                    if(e.type!=SkillAffixType.Status)
                    {if(e.stat==SkillStat.None||e.ailment!=SkillAilment.None||(e.change!=SkillChange.Percent&&e.change!=SkillChange.Flat)||e.interval!=0)throw new InvalidDataException(p+"能力変化の設定が不正です。");}
                    else
                    {
                        if(e.ailment==SkillAilment.None||e.stat!=SkillStat.None)throw new InvalidDataException(p+"状態異常を選んでください。");
                        bool dot=e.ailment==SkillAilment.Poison||e.ailment==SkillAilment.Burn;
                        if(dot&&(e.interval<=0||(e.change!=SkillChange.FixedDamage&&e.change!=SkillChange.MaxHpPercent)))throw new InvalidDataException(p+"継続ダメージには方式と正の間隔が必要です。");
                        if(!dot&&(e.change!=SkillChange.None||e.amount!=0||e.interval!=0||e.stacking==SkillStacking.Stack))throw new InvalidDataException(p+"行動系状態異常は量・間隔0、時間更新または無視です。");
                    }
                    if(e.stacking!=SkillStacking.Stack&&e.stackLimit!=1)throw new InvalidDataException(p+"重ね掛け以外の上限は1です。");effects.Add(e);
                }
                s.affixes=effects.ToArray();if(s.effect==SkillBaseEffect.None&&effects.Count==0)throw new InvalidDataException("効果がありません。");
                string icon=Cell(r,"画像パス"),vfx=Cell(r,"演出パス");
                if(icon!=""){s.icon=AssetDatabase.LoadAssetAtPath<Sprite>(icon);if(s.icon==null)throw new InvalidDataException("画像パスが不正: "+icon);}
                if(vfx!=""){s.effectPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(vfx);if(s.effectPrefab==null)throw new InvalidDataException("演出パスが不正: "+vfx);}
                string projectilePath=Cell(r,"発射物プレファブパス");
                if(projectilePath!="")
                {
                    s.projectilePrefab=AssetDatabase.LoadAssetAtPath<GameObject>(projectilePath);
                    if(s.projectilePrefab==null||s.projectilePrefab.GetComponent<MixMaster.Combat.SkillProjectile>()==null||s.projectilePrefab.GetComponentInChildren<SpriteRenderer>()==null)
                        throw new InvalidDataException("発射物プレファブにはSkillProjectileとSpriteRendererが必要です: "+projectilePath);
                }
                s.executable=true;return s;
            }
            catch{UnityEngine.Object.DestroyImmediate(s);throw;}
        }
        public static readonly string[] PassiveNames={"なし","最大HP","最大MP","攻撃力","魔法攻撃力","防御力","魔法防御力","移動速度","攻撃速度","攻撃範囲","会心率","会心倍率","素材ドロップ率","装備ドロップ率","火属性耐性","水属性耐性","風属性耐性","雷属性耐性","光属性耐性","闇属性耐性","全属性耐性","近接攻撃タイプ","遠距離攻撃タイプ","配合確率","武器取得数","称号抽選回数","敵リスポーン速度","ダンジョン素材獲得量","レイドボス与ダメージ","ファーム経験値率","討伐ゴールド","討伐経験値","スキル回復量","スキル消費MP軽減","スキル再使用短縮",
            "ElementPierce", "FollowUp", "ExecuteDamage", "OpeningDamage", "WoundedDamage", "GuardAtFull", "LifeDrain", "BossSlayer", "HealthyDamage", "LastStandGuard", "KillMaterialFlat", "KillExperiencePercent", "KillGoldPercent"};
        public static readonly string[] MotionTypes={"直進","追尾","拡大直進","その場","ブーメラン","周回後に射出","蛇行","加速","減速停止","遅延追尾","螺旋","往復","感応地雷","収束成長","爆発"};
        public static readonly (ProjectileMotionOption option,string column)[] AdvancedMotionColumns={
            (ProjectileMotionOption.MoveType,"移動タイプ"),(ProjectileMotionOption.TurnSpeed,"追尾旋回速度"),
            (ProjectileMotionOption.GrowSpeed,"拡大速度"),(ProjectileMotionOption.MaximumScale,"最大拡大倍率"),
            (ProjectileMotionOption.OutboundTime,"直進秒"),(ProjectileMotionOption.ReturnSpeed,"帰還速度"),
            (ProjectileMotionOption.OrbitTime,"周回秒"),(ProjectileMotionOption.OrbitRadius,"周回半径"),(ProjectileMotionOption.OrbitAngularSpeed,"周回角速度"),
            (ProjectileMotionOption.DelayedHomingTime,"追尾開始秒"),(ProjectileMotionOption.SpiralAngularSpeed,"螺旋角速度"),(ProjectileMotionOption.SpiralGrowth,"螺旋拡大速度"),
            (ProjectileMotionOption.PingPongDistance,"往復距離"),(ProjectileMotionOption.Reversals,"反転回数"),(ProjectileMotionOption.DestroyAfterReversals,"反転終了で消滅"),
            (ProjectileMotionOption.FollowOwner,"使用者に追従"),(ProjectileMotionOption.RepeatHits,"再命中"),(ProjectileMotionOption.RepeatInterval,"再命中間隔秒"),
            (ProjectileMotionOption.ChargeTime,"収束秒"),(ProjectileMotionOption.ChargeScale,"収束最大拡大倍率"),(ProjectileMotionOption.ChargePower,"収束最大威力倍率"),
            (ProjectileMotionOption.TimedPhase,"時間切替"),(ProjectileMotionOption.PhaseTime,"切替秒"),(ProjectileMotionOption.PhaseType,"切替後移動タイプ"),(ProjectileMotionOption.PhaseSpeed,"切替後速度"),
            (ProjectileMotionOption.Chain,"連鎖"),(ProjectileMotionOption.ChainCount,"連鎖回数"),(ProjectileMotionOption.ChainRadius,"連鎖半径"),(ProjectileMotionOption.ChainPower,"連鎖威力倍率"),
            (ProjectileMotionOption.Split,"分裂"),(ProjectileMotionOption.SplitCount,"子弾数"),(ProjectileMotionOption.SplitAngle,"分裂角度"),(ProjectileMotionOption.SplitPower,"子弾威力倍率"),(ProjectileMotionOption.SplitDepth,"分裂世代数"),
            (ProjectileMotionOption.ExplodeOnHit,"命中時爆発"),(ProjectileMotionOption.ExplodeOnStop,"停止時爆発"),(ProjectileMotionOption.ExplosionRadius,"爆発半径"),(ProjectileMotionOption.ExplosionDuration,"爆発表示秒")};
        private static void ParseAdvancedMotion(Dictionary<string,string> row,List<ProjectileMotionOverride> result)
        {
            var flags=new HashSet<ProjectileMotionOption>{ProjectileMotionOption.DestroyAfterReversals,ProjectileMotionOption.FollowOwner,ProjectileMotionOption.RepeatHits,ProjectileMotionOption.TimedPhase,ProjectileMotionOption.Chain,ProjectileMotionOption.Split,ProjectileMotionOption.ExplodeOnHit,ProjectileMotionOption.ExplodeOnStop};
            foreach(var item in AdvancedMotionColumns)
            {
                string key="発射物_"+item.column,raw=Cell(row,key);if(raw=="")continue;
                float value;
                if(item.option==ProjectileMotionOption.MoveType||item.option==ProjectileMotionOption.PhaseType)
                {int index=Array.IndexOf(MotionTypes,raw);if(index<0)throw new InvalidDataException(key+"の移動タイプが不正です。");value=index;}
                else if(flags.Contains(item.option))value=On(row,key)?1:0;
                else
                {
                    if(!float.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||float.IsNaN(value)||float.IsInfinity(value)||Math.Abs(value)>1000000)throw new InvalidDataException(key+"は有限の数値で指定してください。");
                    bool signed=item.option==ProjectileMotionOption.OrbitAngularSpeed||item.option==ProjectileMotionOption.SpiralAngularSpeed;
                    if(!signed&&value<0)throw new InvalidDataException(key+"は0以上です。");
                    bool integer=item.option==ProjectileMotionOption.Reversals||item.option==ProjectileMotionOption.ChainCount||item.option==ProjectileMotionOption.SplitCount||item.option==ProjectileMotionOption.SplitDepth;
                    if(integer&&(value!=(int)value||value>(item.option==ProjectileMotionOption.SplitDepth?3:16)))throw new InvalidDataException(key+"の整数範囲が不正です。");
                    if((item.option==ProjectileMotionOption.SplitCount||item.option==ProjectileMotionOption.Reversals||item.option==ProjectileMotionOption.PingPongDistance||item.option==ProjectileMotionOption.ExplosionRadius)&&value<=0)throw new InvalidDataException(key+"は0より大きい値です。");
                    if(item.option==ProjectileMotionOption.RepeatInterval&&value<.02f)throw new InvalidDataException(key+"は0.02秒以上です。");
                    if((item.option==ProjectileMotionOption.ChargeScale||item.option==ProjectileMotionOption.MaximumScale)&&value<1)throw new InvalidDataException(key+"は1以上です。");
                    if(item.option==ProjectileMotionOption.SplitAngle&&value>360)throw new InvalidDataException(key+"は360度以下です。");
                }
                result.Add(new ProjectileMotionOverride{option=item.option,value=value});
            }
        }
    }
}
#endif


