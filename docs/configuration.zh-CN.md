# 配置

[English](configuration.md) | 简体中文

BotRoundControl 管理功能的默认值（`LabAPI/configs/<port>/BotRoundControl/config.yml`）：

```yaml
bots_only: false                               # 启用管理功能；true 会关闭管理功能
language: ""                                   # "en"、"cn" 或 ""（客户端语言，回退为中文）
warmup_mode: Standard                          # Standard 或 None
default_warmup_mode: Standard                  # warmup_mode 无效时的后备值
disable_native_respawn_waves_in_warmup: true
human_respawn_delay_ms: 1200
bot_respawn_delay_ms: 2500
spectator_respawn_delay_ms: 5000
respawn_scan_interval_seconds: 0.5
warmup_bot_count: 3                            # 0-10
warmup_bot_role: ChaosRifleman
warmup_human_role: NtfPrivate
default_warmup_arena: SurfacePve
surface_pve_bot_factor: 1.2                    # 1-2
surface_pve_max_bot_count: 6                   # 2-6
heavy_entrance_pvpve_bot_count: 2              # 2-5
light_containment_scp_bot_count: 1             # 固定为 1
disable_warhead_in_warmup: true
disable_lcz_decontamination_in_warmup: true
disable_disarming_in_warmup: true
disable_scp207_health_drain_in_warmup: true
enable_overflow_cleanup: true                  # 需 bots_only: false；与 warmup_mode 无关
cleanup_item_threshold: 80
cleanup_check_interval_seconds: 10
panel:
  enabled: true                                # 注册热身 SSS 菜单（在插件启用时读取）
  show_arena_preset: true
  role_change_cooldown_seconds: 6
  item_grant_cooldown_seconds: 1
  teleport_cooldown_seconds: 1
  arena_switch_cooldown_seconds: 5

```

- `bots_only` 及其控制的所有功能见[热身功能](warmup.zh-CN.md)。
- 热身关闭时，`normal_round_bot_count` 会在原生角色分配之前创建独立的旁观者机器人。它们的角色由原生回合分配和增援波次决定。
  它们不会被维护，也不会在死亡后自动替换；配置的人数会在下一回合重新创建。请在重启服务器之前设置该数量。
- `navigation` 见[导航](navigation.zh-CN.md)。
- `controls` 包含物品策略、原生出生锚点覆盖、三个竞技场预设、冷却组、允许的物品角色和区域，以及限制。
  高影响物品共用 60 秒冷却，且每条命限一个。
- `panel` 包含 SSS 的呈现方式。
- 每个产品都提供 `language`。它们的配置见 [WarmupSafezone](../WarmupSafezone/README.zh-CN.md) 和
  [StatsBots](../StatsBots/README.zh-CN.md)。

## ServerKeybinds

默认情况下，ServerKeybinds 会将其他插件的 Server-Specific Settings 与我们的并存保留。想要独占该菜单的服务器可创建
`LabAPI/configs/<port>/ServerKeybinds/config.yml`：

```yaml
foreign_settings: Block
```

见 [ServerKeybinds README](https://github.com/sl-plugins-cement/serverkeybinds#foreign-settings)（英文）。

## AI 与导航

这些设置属于 `LabAPI/configs/<port>/SCPSLBot/config.yml`：

```yaml
max_bot_count: 10                             # bot_add / 普通回合的数量预算；0 表示禁用这些生成
normal_round_bot_count: 0                     # 0-max_bot_count 个独立的普通回合旁观者机器人
enable_network_registry_recovery: true
force_standard_door_connectors: false
navigation:
  backend: Runtime                             # Runtime（需要已打补丁的服务器资源）或 Authored
  reconcile_interval_seconds: 5
  voxel_size: 0.09
  keycard_area_routing: true
  blocked_crossing_seconds: 45
round_trace:
  enabled: false                               # 将每个回合记录到 <plugin folder>/traces
  sample_interval_seconds: 1

```

`max_bot_count` 接受任意非负整数，并统计所有被跟踪的 SCPSLBot 机器人，包括旁观者。它限制 `bot_add` 和普通回合的生成；
BotRoundControl 维护的热身人数使用其自己的设置。`normal_round_bot_count` 会被限制在该上限以内。更改任一值后需重启服务器。

`round_trace` 每回合写入一个 JSONL 文件，包含每位玩家的位置、角色变化和死亡。可用 `tools/round-map/render_round_map.py`
将其渲染为俯视地图（[用法](../tools/round-map/README.md)，英文）。无论 `enabled` 如何，`bot_trace` 都可按需记录。

决斗配置和玩家命令：[BotRoundControl](../BotRoundControl/README.zh-CN.md)。
