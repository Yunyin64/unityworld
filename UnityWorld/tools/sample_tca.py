"""从战斗素材的 Tca 配置读取槽位类型和模板权重，抽取效果组合。"""

import argparse
from collections import Counter
from itertools import product
import json
import math
from pathlib import Path
import random
import secrets
import sys


TOOLS = Path(__file__).resolve().parent
DEFAULT_DATA = TOOLS.parent / "Data"
VALUE_NAMES = {
    "Self": "己方", "Target": "敌方", "ContestA": "对拼方 A", "ContestB": "对拼方 B",
    "All": "己方全场", "TargetAll": "敌方全场", "Random": "己方随机一卡",
    "TargetRandom": "敌方随机一卡", "Other": "己方其他卡", "Adjacent": "场序相邻卡",
    "AboveOne": "场序前一卡", "AboveAll": "上方所有卡", "BelowOne": "场序后一卡",
    "BelowAll": "场序后方所有卡", "Selected": "选中的卡",
    "GridUp": "上侧共边卡", "GridDown": "下侧共边卡", "GridLeft": "左侧共边卡",
    "GridRight": "右侧共边卡", "GridNeighbor": "四向共边卡",
    "Up": "上", "Down": "下", "Left": "左", "Right": "右", "Neighbor": "四向相邻",
    "None": "任意", "Any": "任意", "Jin": "金", "Mu": "木", "Shui": "水", "Huo": "火", "Tu": "土",
    "Active": "主动", "FaShu": "法术", "FaBao": "法宝", "ZhaoShi": "招式", "Passive": "被动",
    "Wound": "伤势", "GongFa": "功法",
    "Attack": "攻击", "Defend": "防御", "Defense": "防御", "Speed": "速度",
    "Zhan": "斩", "Ci": "刺", "Da": "打", "SheJi": "射击",
    "Shield": "盾牌", "Block": "格挡", "Parry": "招架", "Dodge": "闪避",
    "Equal": "等于", "AtLeast": "至少", "AtMost": "至多", "Win": "胜", "Lose": "负",
    "GainShield": "获得灵盾", "AddArmor": "获得护甲", "AddFortification": "获得坚甲",
    "RecoverMP": "回复 MP", "ReduceMP": "减少 MP", "QiXue": "气血", "HpMax": "生命上限",
    "AmountMaxAdd": "数量上限", "Ci_Changed": "刺击强化", "Zhan_DamageIn_Changed": "斩击抗性",
    "Deflection": "卸力", "Armor": "护甲",
}
ENEMY_DOMAINS = {"Target", "TargetAll", "TargetRandom"}


def read_json(path):
    # 素材表允许整行 // 注释，保留行号以便报告配置错误。
    lines = path.read_text(encoding="utf-8-sig").split("\n")
    return json.loads("\n".join("" if line.lstrip().startswith("//") else line for line in lines))


def load_pool(paths, *, default_weight=1):
    """按素材的 Tca.Weight 取权重。"""
    pool = []
    seen = set()
    for path in paths:
        for raw_entry in read_json(path):
            entry = {key.lower(): value for key, value in raw_entry.items()}
            entry_id = entry["id"]
            if entry_id in seen:
                raise ValueError(f"{path} 含重复条目 {entry_id}")
            seen.add(entry_id)
            tca = entry.setdefault("tca", {})
            if not isinstance(tca, dict):
                raise ValueError(f"{path} 的 {entry_id} 的 Tca 应为配置对象")
            weight = validate_weight(tca.get("Weight", default_weight), entry_id)
            if weight > 0:
                pool.append((entry, weight))
    return pool


def load_typed_pool(paths, allowed_types):
    pool = load_pool(paths)
    for entry, _ in pool:
        if entry["id"] == "cond_none" and "Condition" in allowed_types:
            entry["tca"]["APIType"] = None
            continue
        api_type = entry["tca"].get("APIType")
        if api_type not in allowed_types:
            expected = "、".join(allowed_types)
            raise ValueError(f"{entry['id']} 的 Tca.APIType 为 {api_type or '未填写'}，预期为 {expected}")
    return pool


def validate_weight(weight, entry_id):
    if type(weight) not in (int, float) or not math.isfinite(weight) or weight < 0:
        raise ValueError(f"{entry_id} 的抽样权重须为有限非负数")
    return weight


def draw_pool(rng, pool, count, label):
    if not pool:
        raise ValueError(f"{label} 没有正权重条目")
    entries, weights = zip(*pool)
    return rng.choices(entries, weights=weights, k=count)


def bind_condition_choices(data, conditions):
    # 与 ConditionDefineMgr 共用定义来源。抽取仍写 ID，卡面读显示名。
    catalogs = {}
    for entry, _ in conditions:
        for param in entry.get("paramdefs", []):
            kind = param["Type"]
            if kind == "StageNpcFlag" and kind not in catalogs:
                flags = next(row["ListValue"] for row in read_json(data / "GlobalSetting.json")
                             if row["Key"] == "StageNpcFlags")
                catalogs[kind] = [item for item in flags if item["Type"] == "Long"]
            if kind == "CardDefine" and kind not in catalogs:
                cards = (item for path in sorted((data / "Card").glob("*.json")) for item in read_json(path))
                catalogs[kind] = sorted(cards, key=lambda card: (card["DisplayName"], card["ID"]))
            if kind in catalogs:
                param["Value"] = [item["ID"] for item in catalogs[kind]]
                param["Labels"] = [item["DisplayName"] for item in catalogs[kind]]


def parameter_options(entry):
    options = {}
    for param in entry.get("paramdefs", []):
        if not param["Value"]:
            raise ValueError(f"{entry['id']} 的参数 {param['Name']} 没有可选值")
        options[param["Name"]] = param["Value"]
    return options


def draw_parameters(rng, entry):
    # 先抽模板。参数选项增加不会抬高模板的权重。
    return {name: rng.choice(values) for name, values in parameter_options(entry).items()}


def legal_parameters(entry, options):
    # 逐个排除素材声明的不合法搭配，如缺失灵盾、体魄同步增加 HP。
    exclusions = entry["tca"].get("ExcludedParameterCombinations", [])
    for values in product(*options.values()):
        picked = dict(zip(options, values))
        if not any(rule.items() <= picked.items() for rule in exclusions):
            yield picked


def render_entry(entry, values, card_anchor=False):
    if entry["id"] in {"trigger_none", "cond_none"}:
        return "∅", ""
    params = [f"{name}={json.dumps(value, ensure_ascii=False)}" for name, value in values.items()]
    label = entry["id"]
    node = f"{label}({', '.join(params)})" if params else label
    display_values = {
        name: VALUE_NAMES.get(value, value) if isinstance(value, str) else
        json.dumps(value) if isinstance(value, bool) else "−X" if value < 0 else "X"
        for name, value in values.items()
    }
    if (entry.get("luatemplate", "").startswith("AddNpcBuff(")
            or entry["tca"]["APIType"] in {"Scale", "Condition"}
            or label in {"action_add_stat_buff", "action_generate_mana", "aura_affinity", "aura_affinity_decrease",
                         "aura_damage_resist_scaled", "contest_sheji_scaled"}):
        # Buff 名称和时长标签直接接入描述，数值强度仍用 X 展示。
        for param in entry.get("paramdefs", []):
            name = param["Name"]
            labels = param.get("Labels", [])
            if name in values and labels:
                index = param["Value"].index(values[name])
                if index < len(labels):
                    display_values[name] = labels[index]
    if values.get("CardDomain") == "Self":
        display_values["CardDomain"] = "本卡"
    if label in {"cond_all_cards_in_domain", "cond_random_card"}:
        display_values["Domain"] = "敌方" if values["Domain"] in ENEMY_DOMAINS else "己方"
    description = entry.get("desc", entry.get("displayname", label))
    if card_anchor:
        description = description.replace("来源卡", "此卡")
    if card_anchor and label in {
        "cond_select_directional_cards", "scale_count_directional_cards", "cond_has_directional_card",
    }:
        side = "四向" if values["Direction"] == "Neighbor" else "{Direction}侧"
        kind = "友方" if values["Keyword"] == "Any" else "{Keyword}"
        if entry["tca"]["APIType"] == "Scope":
            description = f"选取与此卡{side}共边的{kind}卡"
        elif entry["tca"]["APIType"] == "Scale":
            description = f"每有一张与此卡{side}共边的{kind}卡"
        else:
            description = f"若此卡{side}有共边{kind}卡"
    if card_anchor and label == "cond_was_card_used_on_side":
        side = "四向" if values["Direction"] == "Neighbor" else "{Direction}侧"
        kind = "友方" if values["Keyword"] == "Any" else "{Keyword}"
        description = f"若发动的是此卡{side}的共边{kind}卡"
    if card_anchor and label == "cond_was_card_displaced":
        description = "若被移动的是此卡"
    if label == "cond_check_consume_count":
        description = "若此卡剩余消耗{Comparison} X 次"
        if values["Amount"] == 0:
            description = "若此卡已耗尽" if values["Comparison"] in {"Equal", "AtMost"} else "此卡是消耗卡"
    if "Rounds" in values:
        if values["Rounds"] == 0:
            description = description.replace("持续{Rounds}轮", "持续至战斗结束")
            description = description.replace("在{Rounds}轮内", "在本场战斗中")
        description = description.replace("，0轮表示本场", "")
    if values.get("StatId") == "HpMax":
        description = "{Domain}生命上限提高 X 点"
    if label == "scale_resource" and values["Resource"] == "SP":
        display_values["Mode"] = {"Current": "每占用", "Missing": "每剩余", "Max": "上限每有"}[values["Mode"]]
    return node, description.replace("?}", "}").format_map(display_values)


def tags_conflict(left, right):
    return bool(
        set(left.get("conflicttags", ())).intersection(right.get("tags", ()))
        or set(right.get("conflicttags", ())).intersection(left.get("tags", ()))
    )


def permits_event(trigger, entry):
    required = entry["tca"].get("RequiresEvent", "None")
    if required == "None":
        return True
    return trigger["id"] != "trigger_none" and (
        required != "SourceCard" or trigger["tca"].get("SourceCard", "None") != "None")


def condition_fits(trigger, condition):
    event = trigger["id"]
    if not permits_event(trigger, condition):
        return False
    if condition["id"] == "cond_check_consume_count" and event not in {"trigger_none", "OnUse"}:
        return False
    return not tags_conflict(trigger, condition)


def action_fits(event, condition, action, params, selected_domain):
    """只判断独立效果的上下文和明确目标，复杂交换效果留给原始抽样。"""
    domain = params.get("Domain")
    card_domain = params.get("CardDomain")
    target_is_enemy = (selected_domain if domain == "Selected" else domain) in ENEMY_DOMAINS
    ending = action["tca"]["APIType"]
    triggered = event != "trigger_none"
    if triggered and (ending == "Aura" or ending == "Contest" and condition["tca"]["APIType"] not in (None, "Condition")):
        return False
    hook = event if triggered else action["tca"].get("Hook", "Apply" if ending == "Action" else ending).format_map(params)
    for entry in (condition, action):
        allowed = entry["tca"].get("AllowedHooks", [])
        blocked = entry["tca"].get("BlockedHooks", [])
        if (allowed and hook not in allowed and ending not in allowed) or hook in blocked or ending in blocked:
            return False
    has_card_selection = condition["tca"]["APIType"] == "Scope"
    uses_selected_cards = "Selected" in (domain, card_domain)
    if has_card_selection != uses_selected_cards:
        return False
    if condition["tca"]["APIType"] == "Scale":
        # 计数要传给明确的数值参数，例如光环的 Delta。
        if type(params.get(action["tca"].get("ScaleParam"))) not in (int, float):
            return False
    elif action["tca"].get("ScaleParam"):
        return False
    # 用角色归属明确改哪一方。两名参战者的 A/B 索引只用于原始预览。
    if domain in {"ContestA", "ContestB"}:
        return False
    if card_domain == "Selected" and target_is_enemy != (selected_domain in ENEMY_DOMAINS):
        return False
    if card_domain in {"Adjacent", "Self"} and target_is_enemy:
        return False
    if card_domain == "Self":
        return False  # 单效果只登记加值的卡自身没有拼点入口。
    if action["id"] == "action_add_artifact_power" and params["Rounds"] == 1 and event != "OnRoundStart":
        return False
    if event == "OnRoundEnd" and params.get("Rounds") == 1:
        return False
    return True


def draw_compatible(rng, triggers, conditions, actions, count):
    # 筛掉没有合法后续的 T/C，再按 JSON 权重逐栏抽取。
    action_cache = {}
    condition_options = {
        condition["id"]: parameter_options(condition) for condition, _ in conditions
    }
    side_use = condition_options.get("cond_was_card_used_on_side")
    if side_use:
        side_use["Keyword"] = [keyword for keyword in side_use["Keyword"] if keyword != "Passive"]
    action_options = [
        (action, weight, parameter_options(action)) for action, weight in actions
    ]
    trigger_pool = []
    for trigger, trigger_weight in triggers:
        condition_pool = []
        for condition, condition_weight in conditions:
            if not condition_fits(trigger, condition):
                continue
            options = condition_options[condition["id"]]
            variants = []
            for picked in legal_parameters(condition, options):
                selected_domain = picked.get("Domain", "Self")
                key = (trigger["id"], condition["id"], selected_domain)
                if key not in action_cache:
                    action_cache[key] = compatible_actions(trigger, condition, selected_domain, action_options)
                pool, available_params = action_cache[key]
                if pool:
                    variants.append((picked, pool, available_params))
            if variants:
                condition_pool.append(((condition, variants), condition_weight))
        if condition_pool:
            trigger_pool.append(((trigger, condition_pool), trigger_weight))

    for trigger, condition_pool in draw_pool(rng, trigger_pool, count, "可组合的 Trigger"):
        event = trigger["id"]
        condition, variants = draw_pool(rng, condition_pool, 1, event + " 的 Condition 素材")[0]
        picked, pool, available_params = rng.choice(variants)
        action = draw_pool(rng, pool, 1, event + " / " + condition["id"] + " 的 Action 素材")[0]
        params = available_params[action["id"]]
        yield trigger, condition, action, picked, rng.choice(params)


def compatible_actions(trigger, condition, selected_domain, action_options):
    pool = []
    available_params = {}
    for action, weight, options in action_options:
        if not permits_event(trigger, action) or tags_conflict(action, trigger) or tags_conflict(action, condition):
            continue
        legal = []
        for params in legal_parameters(action, options):
            if action_fits(trigger["id"], condition, action, params, selected_domain):
                legal.append(params)
        if legal:
            pool.append((action, weight))
            available_params[action["id"]] = legal
    return pool, available_params


def sample(data, count, seed, raw=False):
    triggers = load_pool(sorted((data / "Trigger").glob("*.json")), default_weight=0)
    # 旧实验先抽触发，再抽条件和动作。“无额外触发”的 34 份只属于这套抽样。
    triggers.append(({"id": "trigger_none"}, 34))
    conditions = load_typed_pool(sorted((data / "Condition").glob("*.json")), ("Condition", "Scope", "Scale"))
    bind_condition_choices(data, conditions)
    actions = load_typed_pool(sorted((data / "Action").glob("*.json")), ("Action", "Contest", "Aura"))

    rng = random.Random(seed)
    if raw:
        triples = zip(
            draw_pool(rng, triggers, count, "Trigger"),
            draw_pool(rng, conditions, count, "Condition"),
            draw_pool(rng, actions, count, "Action"),
        )
        draws = ((t, c, a, draw_parameters(rng, c), draw_parameters(rng, a)) for t, c, a in triples)
    else:
        draws = draw_compatible(rng, triggers, conditions, actions, count)
    totals = Counter()
    results = []
    for number, (trigger, condition, action, c_params, a_params) in enumerate(draws, start=1):
        trigger_prefix = "Trigger → " if trigger["id"] != "trigger_none" else ""
        condition_type = condition["tca"]["APIType"]
        shape = trigger_prefix + ("Condition → " if condition_type else "") + "Action"
        typed_shape = trigger_prefix + (f"{condition_type} → " if condition_type else "") + action["tca"]["APIType"]
        totals[shape] += 1
        # 旧模拟只展示事件名。正式工作台使用 ParamDefs 展开触发文案。
        trigger_node = trigger["id"] if trigger_prefix else "∅"
        condition_node, condition_desc = render_entry(condition, c_params, card_anchor=not raw)
        action_node, action_desc = render_entry(action, a_params)
        trigger_desc = "" if trigger_node == "∅" else trigger["displayname"]
        if not raw and trigger["id"] in {
            "OnUse", "OnApply", "OnAttack", "OnDefend", "OnStraight",
            "OnBaseManaDraw", "OnManaDraw", "OnHeal",
            "OnDamage", "OnCardDisplaced", "OnDisplaceOtherCard", "OnCardLeave",
        }:
            trigger_desc = "己方" + trigger_desc
        if not raw and trigger["id"] == "OnMPChanged":
            trigger_desc = "己方 " + trigger_desc
        if not raw and trigger["id"] == "OnExhausted":
            trigger_desc = "本卡耗尽时"
        if not raw and trigger["id"] == "OnUse" and condition["id"] == "cond_check_consume_count":
            trigger_desc = "此卡发动后"
        description = "，".join(part for part in (trigger_desc, condition_desc, action_desc) if part).replace("则，", "则")
        results.append(
            f"{number:03} {shape} [{typed_shape}] | {trigger_node} | {condition_node} | {action_node} | {description}"
        )

    return [
        f"种子 {seed} | 共 {count} 条 | {'原始抽样' if raw else '成卡候选'} | " + " | ".join(
            f"{shape} {totals[shape]}" for shape in ("Trigger → Action", "Trigger → Condition → Action", "Condition → Action", "Action")
        ),
        "编号 素材来源 [槽位类型] | 触发 | 条件 | 动作 | 中文效果",
        *results,
    ]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--count", type=int, default=100, help="抽样条数，默认 100")
    parser.add_argument("--seed", type=int, help="固定种子，省略时生成随机种子")
    parser.add_argument("--data-dir", type=Path, default=DEFAULT_DATA, help="替代 TCA 数据目录")
    parser.add_argument("--raw", action="store_true", help="独立抽取 T/C/A，用于排查不合理的组合")
    parser.add_argument("--output", type=Path, help="写入新的 UTF-8 文本文件")
    args = parser.parse_args()
    if args.count < 1:
        parser.error("--count 必须大于零")

    seed = args.seed if args.seed is not None else secrets.randbits(64)
    try:
        lines = sample(args.data_dir, args.count, seed, args.raw)
        output = "\n".join(lines) + "\n"
        if args.output:
            with args.output.open("x", encoding="utf-8", newline="\n") as file:
                file.write(output)
        else:
            if hasattr(sys.stdout, "reconfigure"):
                sys.stdout.reconfigure(encoding="utf-8")
            print(output, end="")
    except (OSError, KeyError, TypeError, ValueError) as error:
        parser.exit(1, f"抽样失败：{error}\n")


if __name__ == "__main__":
    main()
