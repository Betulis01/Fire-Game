## audio (done)
- Keeps AudioSpace custom falloff; Unity rolloff flat (spatialBlend 1). Vector3 overloads added (Sfx.Play(e,Vector3) etc).
- RISK: gameplay-A events (ItemEvents, DropOnHit/DropOnDeath.Dropped, PlacementGhost.Cancelled, XP) must pass real 3D world positions, not (x,y,0).
- RISK: Debug/AudioDebugOverlay (gameplay-B) uses cam.ScreenToWorldPoint -> needs Ground.ScreenToGround.
- Converter: CollideAudio/CollideAnimation props need 3D trigger + kinematic RB.
## render-ui (done)
- AimIndicator.arrow now Renderer; converter: keep SpriteRenderer on AimIndicator obj OR copy sprite to arrowSprite.
- Sprites/Default shader must be in Always Included Shaders (or assign URP unlit material).
- Prompt callers (PlayerInteractor, ItemReceiver, PlacementGhost, BuildRequirement) must pass 3D points incl. height.
- Nameplate.Anchor / StationInteractable.menuOffset: y = height above ground.
- Ground quads at y=0.02 -> ground mesh must be at y=0.
## gameplay-B (done)
- UserInput.AimPoint/PointerWorld now returns world point ON GROUND (x,0,z). New overloads AimDirection(Vector3,Camera), AimGroundPoint, PointerGround.
- ThrownItem.Launch assumed ground world points (y=0) + startHeight -> verify gameplay-A.
- TargetHighlight must keep SetInteract/SetTarget/ClearTarget (render).
- Highlightable MPB clears may wipe hit-flash MPB -> check with FlashOnHit.
- Converter: player/enemy Rigidbody+CapsuleCollider; InteractZone children trigger on Interactable layer + kinematic RB; aimOrigin children: old local Y -> height; ground tiles need GroundSurface + trigger collider in TerrainMap.groundMask; Environment Light2D -> directional Light; camera orthographicSize=3 kept; _EMISSION keyword on materials; berries child BlueBerryBush_Berries.
- New file Mechanics/Ground/GroundSurface.cs.
## gameplay-A (done)
- Hurtbox.hurtCollider Collider; converter: trigger CapsuleCollider on "HurtboxArea" child.
- Projectile prefab: kinematic RB + trigger; Arrow tip +Z. Thrown Axe: set model = StoneAxe.
- Hands anchors -> grip bones. Materials need emission for flash.
- RISK: EntityDeath may double-play death with EnemyAnimator. ShieldBlock handRig localPosition vs animator.
- render: PlayerAnimator/HeldItemSorter must not expect hand swap west; drop Shield.SetFacing call.
## render visuals (done)
- Stubs [Obsolete3D]: HeldItemSorter, ShadowLight, FloorAnchor, SpriteShadow, YSort, SpriteLayerFollower, SnowTrailCanvas, RandomSprite.
- Converter: Player Hands.leftHand/rightHand = grip.L/grip.R; PlayerAnimator.handRig=null, animator=null; optional run_backwards state (run speed -1);
  OcclusionProbe child trigger CapsuleCollider layer OcclusionProbe under player RB.
- SwingArc prefabs: SwingEffectOrienter.arcRadius = 1.25/1.15/0.95/1.4 × import scale (axe/sword/fist/bow), yawOffset 0, DestroyAfterAnimation.
- SnowTrail.footprintPrefab = SnowFootprint prefab; GroundSplatter.decalPrefabs = BloodDecal_Ground_A..D.
- OccluderFade "Occluder" child: trigger BoxCollider layer Occluder behind prop (+Z); optional fadeMaterial.
- FireLight: remove Light2D, leave light2D empty (auto-creates at light_anchor). FireRender: keep outSprite non-null or hideWhenOut.
- Prop controllers: default loop state; ores/stone/dummy default "hit". Clear old PropArt.controller.
- Materials: enable _EMISSION. Gear models need "Model" child.
- RISK: Tool.SpawnSwingEffect must use origin.ToWorld(); FlashOnHit vs highlight MPB clearing.
