# 特殊武器

[English](special-weapons.md) | 简体中文

特殊武器是管理员通过 RA [`special_weapon grant`](commands.zh-CN.md) 发放的额外物品。它们只在 Standard 热身期间存在。
每件武器都是带有被跟踪序列号的原生载体物品，代码位于 `BotRoundControl/Warmup/SpecialWeapons/`。

设置 `special_weapons.allow_player_requests: true` 后，它们也会出现在热身的 `Request item` 菜单中。
默认值为 `false`。

| 武器 | 载体 | 工作方式 |
| --- | --- | --- |
| Graviton Disruptor (`graviton-disruptor`) | `ParticleDisruptor` | 原生射击，并在命中处产生重力冲击波，每次射击之间会充能。真实玩家会被击退；机器人和 dummy 承受伤害但不会移动。 |
| Guided Rocket Launcher (`guided-rocket`) | `GunShotgun` | 主要使用发射一枚慢速火箭。准星附近可见的敌人会被锁定；否则直线飞行。掩体会打断锁定。每台发射器会被其最后一枚火箭耗尽。 |
| AK-12 (`ak-12`) | `GunAK` | 锁定配件为 Muzzle Booster 和前握把，射速为每分钟 571 发，而 AK 为 510 发，每发伤害为 0.88 倍，因此每秒伤害保持不变。发放时还会增加备弹。 |

发射器需要在 设置 > Server-Specific Settings > Gameplay 下绑定 **Primary Use**。服务器无法检测未绑定的按键，
因此装备提示会对此作出说明。

## 所有武器通用的规则

- 菜单请求共用 `high-impact` 请求组：60 秒，每条命一次。RA 发放不受这些限制。
- 武器与其玩家绑定。它不能被丢弃，并会在死亡、更换角色和离开 Standard 热身时结束。受管机器人无法获得或拾取它。
- 攻击遵守竞技场、决斗和安全区规则。不经过原生射击的武器，会通过 `ISpecialWeaponHost.CanFire` 询问这些规则已在使用的同一个原生射击前事件。
- Tutorial 不在竞技场管理范围内，因此其命中只由原生阵营规则决定。友军伤害关闭时，两名 Tutorial 玩家无法用这些武器或任何其他武器互相伤害。

设置位于 BotRoundControl 配置中的 `special_weapons` 下。被禁用的武器无法通过任一途径发放。
请求冷却和限制位于其 `controls.items` 条目中，其 `item_id` 为 `special:<weapon id>`。

## 添加武器

1. 添加一个 `SpecialWeaponKind` 值，以及 `SpecialWeaponsConfig` 上的配置类。
2. 在 `Weapons/` 中继承 `SpecialWeapon`。只重写该武器需要的钩子。尽可能让由扳机驱动的行为保持在原生枪械路径上；
   只有按键发射的武器才设置 `UsesAbilityKeys` 并重写 `OnPrimaryDown`，它必须先调用 `Host.CanFire`，之后调用 `Host.NotifyAttacked`。
3. 在 `SpecialWeaponsRuntime` 构造函数中注册它。
4. 向 `SpecialWeaponCatalogDefaults.Weapons` 添加一行。现有配置会在下次加载时获得该条目和竞技场权限。
5. 将模型以 `<id>.mer.json` 放入 `Assets/`。它们会被自动嵌入；用 `EmbeddedItemModels.Load` 加载。

伤害必须经过 `Host.CanHit` 和原生伤害处理器，这样竞技场、决斗和安全区保护才能继续生效。运行时负责跟踪和物品生命周期；
武器只在 `OnItemRemoved` 和 `OnRoundReset` 中清除自己的状态。

## 已知限制

- 客户端会对其自身预制体的自动射击限速，因此服务器无法将其提高到原生配件所能给予的水平之上。AK-12 的每分钟 571 发就是 AK 的上限。
- 发射器的唯一模型对所有人可见，因此通过 SCP-268 隐身的玩家仍会显示它。
- 发射器在拿出时会隐藏原生物品，因此其他系统会认为玩家双手为空，角色的手臂也会在扛起的模型下保持放松姿态。

## 测试

`BotRoundControl/tests/offline-special-weapons.ps1` 是真实客户端的演练脚本，
`offline-special-weapons-observer.ps1` 使用 `--clients 2` 覆盖第三人称视角以及对玩家的命中。
`package-special-weapons.py` 构建它们的候选包并打印运行命令。它通过 RA `special_weapon grant` 发放；
离线客户端无法按下面板上的 Grant 按钮。
