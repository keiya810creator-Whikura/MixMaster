using MixMaster.Core;
using System.Collections.Generic;
using UnityEngine;

namespace MixMaster.Combat
{
    [DisallowMultipleComponent]
    public sealed class SkillProjectile : MonoBehaviour
    {
        [Header("CSVの指定が空欄なら、この設定を使用")]
        [SerializeField] private ProjectileMotion defaults = new ProjectileMotion();
        [InspectorName("回転させる見た目（空欄ならSpriteRenderer）")]
        [SerializeField] private Transform rotatingVisual;
        public ProjectileMotion Defaults => defaults;
#if UNITY_EDITOR
        public void ConfigureDefaults(ProjectileMotion settings) => defaults = settings.Copy();
#endif
        private ProjectileMotion motion;
        private SkillActor owner, target;
        internal bool IsEnemyProjectile { get; private set; }
        private SkillSO skill;
        private CharacterStats power;
        private MaterialDropSourceInfo source;
        private ProjectilePath path;
        private float end;
        private float powerScale=1,explosionStart;
        private Vector3 baseScale;
        private bool exploding,hasSplit,forcedHoming;
        private float nextEffect,burstStartedAt,burstSeconds;
        private bool burstWasActive;
        private bool needsRightFacingCorrection;
        private Vector3 baseVisualScale;
        private Vector3 lastFollowPosition;
        private int generation,jumps;
        private SpriteRenderer visual;
        private Color baseColor;
        private sealed class SpawnBudget { public int remaining=64; }
        private SpawnBudget budget;
        private readonly Dictionary<SkillActor,float> lastHits=new Dictionary<SkillActor,float>();
        private readonly List<SkillActor> hits=new List<SkillActor>();
        private readonly List<SkillActor> expiredHits=new List<SkillActor>();
        private readonly HashSet<SkillActor> collided = new HashSet<SkillActor>();
        private readonly HashSet<SkillActor> affected = new HashSet<SkillActor>();
        private static Sprite fallback;
        private static Texture2D fallbackTexture;
        internal static GameObject ResolvePrefab(SkillSO skill) => skill.projectilePrefab != null
            ? skill.projectilePrefab : Resources.Load<GameObject>("Skills/CommonSkillProjectile");

        public static ProjectileMotion ResolveMotion(SkillSO skill,ProjectileMotion prefabDefaults)
        {
            var result=(prefabDefaults??new ProjectileMotion()).Copy();
            if(skill.useProjectileMotionOverrides){if(skill.projectileMotionOverrides!=null)foreach(var option in skill.projectileMotionOverrides)result.Apply(option);}
            else result.homing=skill.homing;
            return result;
        }
        public static void Launch(SkillActor owner, SkillActor target, SkillSO skill, CharacterStats power, MaterialDropSourceInfo source)
        {
            Vector3 origin=owner.SkillEffectPosition(skill),destination=target.SkillEffectPosition(skill);
            Spawn(owner,target,skill,power,source,skill.spawnPosition==SkillSpawnPosition.Target?destination:origin,(destination-origin).normalized,0,1,new SpawnBudget(),null);
        }
        private static bool PreserveSpriteOrientation(SkillSO definition)
        {
            if (definition.effect == SkillBaseEffect.Heal) return true;
            if (definition.effect == SkillBaseEffect.Damage || definition.affixes == null) return false;
            foreach (var affix in definition.affixes)
                if (affix != null && (affix.type == SkillAffixType.Buff || affix.type == SkillAffixType.Debuff)) return true;
            return false;
        }
        private static SkillProjectile Spawn(SkillActor owner,SkillActor target,SkillSO skill,CharacterStats power,MaterialDropSourceInfo source,Vector3 position,Vector3 direction,int generation,float scale,SpawnBudget budget,SkillActor exclude)
        {
            if(budget.remaining--<=0)return null;
            var prefab=ResolvePrefab(skill);
            var rotation=PreserveSpriteOrientation(skill)&&prefab!=null?prefab.transform.rotation:Quaternion.identity;
            var go=prefab!=null?Instantiate(prefab,position,rotation):new GameObject("SkillProjectile_"+skill.skillId);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,owner.gameObject.scene);
            go.transform.position=position;
            var renderer=go.GetComponentInChildren<SpriteRenderer>();
            if(renderer==null)renderer=go.AddComponent<SpriteRenderer>();
            if (fallback == null) fallback = SwordSpriteUtility.CreateDefault(out fallbackTexture, true);
            // An authored sprite/tint is preserved; the skill icon belongs to the UI.
            if(renderer.sprite==null)renderer.sprite=fallback;
            if(prefab==null){renderer.sortingOrder=60;go.transform.localScale=Vector3.one*0.2f;}
            if(renderer.transform==go.transform)
            {
                var child=new GameObject("Visual");child.transform.SetParent(go.transform,false);
                var replacement=child.AddComponent<SpriteRenderer>();replacement.sprite=renderer.sprite;replacement.color=renderer.color;
                replacement.sharedMaterial=renderer.sharedMaterial;replacement.sortingLayerID=renderer.sortingLayerID;replacement.sortingOrder=renderer.sortingOrder;
                replacement.flipX=renderer.flipX;replacement.flipY=renderer.flipY;renderer.enabled=false;renderer=replacement;
            }
            var p=go.GetComponent<SkillProjectile>()??go.AddComponent<SkillProjectile>();
            p.motion=ResolveMotion(skill,p.defaults);
            if(p.motion.moveType==SkillProjectileMoveType.Burst)p.motion.piercing=true;
            if(skill.followTarget!=SkillFollowTarget.None)p.motion.followOwner=false;
            p.owner=owner;p.target=target;p.skill=skill;p.power=ReincarnationRules.CopyStats(power);p.source=source;
            p.IsEnemyProjectile = owner.IsEnemy;
            p.path=new ProjectilePath(position,direction,skill.projectileSpeed,p.motion);p.collided.Clear();p.affected.Clear();p.lastHits.Clear();
            if(exclude!=null){p.collided.Add(exclude);p.affected.Add(exclude);p.lastHits[exclude]=Time.time;}
            p.end=Time.time+skill.projectileLifetime;p.baseScale=go.transform.localScale;p.visual=renderer;p.baseColor=renderer.color;
            p.generation=generation;p.powerScale=scale;p.budget=budget;p.hasSplit=p.exploding=p.forcedHoming=false;p.jumps=0;
            p.nextEffect=Time.time+Mathf.Max(.02f,skill.effectInterval);
            p.lastFollowPosition=p.FollowPosition();p.burstWasActive=false;p.baseVisualScale=renderer.transform.localScale;
            p.needsRightFacingCorrection = !PreserveSpriteOrientation(skill) &&
                (skill.targetType == SkillTargetType.SingleEnemy || skill.targetType == SkillTargetType.AreaAroundTarget) &&
                renderer.sprite.name.StartsWith("UniqueSkillFX_", System.StringComparison.Ordinal);
            if (p.ApplyRightFacingCorrection()) p.FaceTravelDirection(p.path.Direction);
            p.UpdateSkillVisual();
            SkillEffectVisibility.Track(go);
            if(skill.effectTiming==SkillEffectTiming.Spawn)p.ApplyTimedEffect();
            return p;
        }
        private bool ApplyRightFacingCorrection()
        {
            if (!needsRightFacingCorrection) return false;
            if (!forcedHoming)
            {
                switch (path.CurrentMode)
                {
                    case SkillProjectileMoveType.Stay:
                    case SkillProjectileMoveType.ProximityMine:
                    case SkillProjectileMoveType.ChargeGrow:
                    case SkillProjectileMoveType.Burst:
                        return false;
                }
            }

            // Existing directional projectiles use local +Y as forward. These sprites are drawn facing +X.
            // Keep the prefab's authored image angle and apply the extra +90° only to its visual.
            var spriteTransform = visual.transform;
            spriteTransform.localRotation *= Quaternion.Euler(0, 0, 90f);
            needsRightFacingCorrection = false;
            return true;
        }

        private void FaceTravelDirection(Vector3 direction)
        {
            transform.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
        }

        private bool IsArea => skill.radius>0&&(skill.application==SkillApplication.EnemiesInArea||skill.application==SkillApplication.AlliesInArea);
        private bool BurstVisual => path.CurrentMode==SkillProjectileMoveType.Burst ||
            (IsArea&&skill.effect==SkillBaseEffect.Damage&&skill.effectTiming==SkillEffectTiming.Spawn&&path.CurrentMode==SkillProjectileMoveType.Stay);
        private void FitVisual(float radius)
        {
            if(visual==null||visual.sprite==null)return;
            var parent=visual.transform.parent;
            visual.transform.localScale=SkillVisualMath.FitDiameter(visual.sprite.bounds.size,parent!=null?parent.lossyScale:Vector3.one,radius,baseVisualScale.z);
        }
        private void ApplyVisualBurst(float progress,float start)
        {
            if(visual==null)return;
            visual.transform.localScale*=SkillVisualMath.BurstScale(progress,start);
            var color=baseColor;color.a*=SkillVisualMath.BurstAlpha(progress);visual.color=color;
        }
        private void UpdateSkillVisual()
        {
            if(visual==null)return;
            visual.transform.localScale=baseVisualScale;visual.color=baseColor;
            if(IsArea&&skill.fitSpriteToArea)FitVisual(skill.radius);
            else if(path.CurrentMode==SkillProjectileMoveType.Burst&&skill.fitSpriteToArea)FitVisual(motion.explosionRadius);
            if(BurstVisual)
            {
                if(!burstWasActive){burstStartedAt=Time.time;burstSeconds=Mathf.Max(.02f,Mathf.Min(end-Time.time,skill.burstVisualDuration));burstWasActive=true;}
                ApplyVisualBurst((Time.time-burstStartedAt)/burstSeconds,skill.burstVisualStartScale);
            }
            else burstWasActive=false;
        }
        private Vector3 AimPosition(SkillActor actor) => actor.SkillEffectPosition(skill);
        private Vector3 FollowPosition() => skill.followTarget==SkillFollowTarget.Target&&target!=null?AimPosition(target):AimPosition(owner);
        private void ApplyTimedEffect()
        {
            if(owner!=null)owner.Execute(skill,target,transform.position,power,source,null,powerScale);
        }
        private void Update()
        {
            if (Time.timeScale<=0) return;
            if(skill==null||motion==null)return; // A prefab can also be previewed without being launched.
            if (owner==null || !owner.isActiveAndEnabled) {Destroy(gameObject);return;}
            if(exploding)
            {
                float t=Mathf.Clamp01((Time.time-explosionStart)/Mathf.Max(.02f,motion.explosionDuration));
                if(visual!=null){visual.transform.localScale=baseVisualScale;FitVisual(motion.explosionRadius);ApplyVisualBurst(t,skill.burstVisualStartScale);}
                if(t>=1)Destroy(gameObject);return;
            }
            if(Time.time>=end){Destroy(gameObject);return;}
            if(skill.followTarget==SkillFollowTarget.Target&&(target==null||!target.Alive)){Destroy(gameObject);return;}
            bool targetValid=target!=null&&target.Alive&&target.gameObject.scene==gameObject.scene&&
                (!IsEnemyProjectile||target.IsEnemy||!MapArrivalTargeting.BlocksHostileTargeting(this));
            if(skill.followTarget!=SkillFollowTarget.Target&&(!targetValid||collided.Contains(target))){target=Nearest(transform.position,float.MaxValue);targetValid=target!=null;}
            path.Step(motion,Time.deltaTime,AimPosition(owner),targetValid?AimPosition(target):transform.position,targetValid,forcedHoming);
            if(path.CurrentMode==SkillProjectileMoveType.Burst)motion.piercing=true;
            Vector3 next=path.Position;
            if(skill.followTarget==SkillFollowTarget.Owner||(skill.followTarget==SkillFollowTarget.Target&&targetValid))
            {
                Vector3 follow=FollowPosition();Vector3 delta=follow-lastFollowPosition;
                path.Translate(delta);next+=delta;transform.position+=delta;lastFollowPosition=follow;
            }
            Vector3 segment=next-transform.position;
            if (ApplyRightFacingCorrection()) FaceTravelDirection(segment.sqrMagnitude>.000001f ? segment : path.Direction);
            hits.Clear();
            if(skill.effectTiming==SkillEffectTiming.Hit&&path.AllowHits)foreach(var candidate in SkillActor.Active)
            {
                if(!owner.ProjectileTargetAllowed(skill,candidate))continue;
                if(lastHits.TryGetValue(candidate,out float last)&&(!motion.repeatHits||Time.time-last<Mathf.Max(.02f,motion.repeatInterval)))continue;
                Vector3 point=AimPosition(candidate);
                Vector3 delta=point-transform.position;
                float t=segment.sqrMagnitude>0?Mathf.Clamp01(Vector3.Dot(delta,segment)/segment.sqrMagnitude):0;
                float radius=motion.hitRadius*path.Scale;
                if((transform.position+segment*t-point).sqrMagnitude<=radius*radius)hits.Add(candidate);
            }
            if(hits.Count>1){Vector3 hitSegment=segment;hits.Sort((a,b)=>Vector3.Dot(AimPosition(a)-transform.position,hitSegment).CompareTo(Vector3.Dot(AimPosition(b)-transform.position,hitSegment)));}
            foreach(var hit in hits)
            {
                if(hit==null||!hit.Alive)continue;
                if(motion.repeatHits)
                {
                    expiredHits.Clear();
                    foreach(var old in affected)
                        if(old==null||!lastHits.TryGetValue(old,out float last)||Time.time-last>=Mathf.Max(.02f,motion.repeatInterval))expiredHits.Add(old);
                    foreach(var old in expiredHits)affected.Remove(old);
                }
                collided.Add(hit);lastHits[hit]=Time.time;
                owner.Execute(skill,hit,hit.transform.position,power,source,affected,powerScale*path.Power);
                foreach(var a in affected)if(!lastHits.TryGetValue(a,out float previous)||Time.time-previous>=Mathf.Max(.02f,motion.repeatInterval))lastHits[a]=Time.time;
                Split(hit);
                if(motion.explodeOnHit||path.CurrentMode==SkillProjectileMoveType.ProximityMine){transform.position=hit.transform.position;Explode(usedHitSlots: 1);return;}
                if(motion.chain&&jumps<Mathf.Max(0,motion.chainCount))
                {
                    var following=Nearest(hit.transform.position,motion.chainRadius);
                    if(following!=null){jumps++;powerScale*=Mathf.Max(0,motion.chainPower);target=following;forcedHoming=true;Vector3 point=AimPosition(hit);Vector3 dir=(AimPosition(following)-point).normalized;path.Redirect(point+dir*.25f,dir);transform.position=path.Position;return;}
                }
                if(!motion.piercing&&!motion.repeatHits){Destroy(gameObject);return;}
            }
            transform.position=next;
            if(skill.effectTiming==SkillEffectTiming.Interval&&Time.time>=nextEffect)
            {nextEffect=Time.time+Mathf.Max(.02f,skill.effectInterval);ApplyTimedEffect();}
            transform.localScale=baseScale*path.Scale;
            UpdateSkillVisual();
            if(path.StoppedNow&&motion.explodeOnStop){Explode();return;}
            if(path.Finished){Destroy(gameObject);return;}
            // Support sprites retain their authored orientation, including the child image angle.
            if(PreserveSpriteOrientation(skill))return;
            Transform rotating=rotatingVisual!=null?rotatingVisual:visual!=null?visual.transform:transform;
            if(!motion.spin||rotating!=transform)
                FaceTravelDirection(segment.sqrMagnitude>.000001f ? segment : path.Direction);
            if(motion.spin)rotating.Rotate(0,0,motion.spinSpeed*Time.deltaTime);
        }
        private SkillActor Nearest(Vector3 origin,float radius)
        {
            SkillActor best=null;float distance=radius*radius;
            bool hideFieldParty=IsEnemyProjectile&&MapArrivalTargeting.BlocksHostileTargeting(this);
            foreach(var a in SkillActor.Active)
            {
                if(collided.Contains(a)||!owner.ProjectileTargetAllowed(skill,a)||(hideFieldParty&&!a.IsEnemy))continue;
                float d=(a.transform.position-origin).sqrMagnitude;
                if(d<distance){distance=d;best=a;}
            }
            return best;
        }
        private void Split(SkillActor hit)
        {
            if(!motion.split||hasSplit||generation>=Mathf.Clamp(motion.splitDepth,0,3))return;hasSplit=true;
            int count=Mathf.Clamp(motion.splitCount,1,16);
            for(int i=0;i<count;i++)
            {
                float angle=(count==1?0:-motion.splitAngle*.5f+motion.splitAngle*i/(count-1))*Mathf.Deg2Rad;
                Vector3 forward=path.Direction;var dir=new Vector3(forward.x*Mathf.Cos(angle)-forward.y*Mathf.Sin(angle),forward.x*Mathf.Sin(angle)+forward.y*Mathf.Cos(angle),0);
                Spawn(owner,target,skill,power,source,AimPosition(hit)+dir*.35f,dir,generation+1,powerScale*Mathf.Max(0,motion.splitPower),budget,hit);
            }
        }
        private void Explode(int usedHitSlots = 0)
        {
            if(exploding)return;exploding=true;explosionStart=Time.time;
            if(visual!=null){FitVisual(motion.explosionRadius);ApplyVisualBurst(0,skill.burstVisualStartScale);}
            owner.Execute(skill,null,transform.position,power,source,affected,powerScale*path.Power,Mathf.Max(.01f,motion.explosionRadius),usedHitSlots);
        }
    }
}



