# LLM 智能人集成

运行链路为：`World State → AgentContext → AgentDecisionService → AgentDecisionValidator → DemoBossController`。DeepSeek 只生成高层意图；坐标、寻路、攻击、碰撞、伤害、时间、金钱、命运与存档仍由 Unity 管理。

每名 Boss 独立保存最多 30 条重要记忆，并按事件重要度、可靠度、重复次数和新鲜度选取最相关的 12 条发给模型。短时间重复事件会合并计数。上下文只包含该 Boss 自己的状态、真实看见或认识的人、有向信任与疑心、合作/复仇状态、最后已知地点和亲历事件，不会发送未获得的姓名、隐藏目标实时位置或未知死亡状态。只听见事件时，未辨认的说话者和目标都会保存为未知编号；夜间只有双方佩戴合作面具的同伙能写入精确身份，匿名信息不会通过长期记忆旁路泄漏。追踪对象离开视野后，Unity 只会前往最后目击地点并重新规划。

白天、夜晚开始，行动完成，到达最后位置，战斗结束，严重受伤，得知姓名，被攻击/背叛，合作变化与计划失败会触发重新规划。请求使用优先队列，严重受伤、背叛和受击优先；紧急事件会使旧结果失效。同一 Agent 的常规冷却为 16 秒、紧急冷却为 3 秒，最多同时发出 4 个请求。Boss 在等待网络时立刻使用本地方案，LLM 合法结果抵达后会即时接管下一项高层计划。

模型输出固定为 `actionId / targetId / targetLocation / reason / memoryNote / strategicGoal / confidence / replanAfterSeconds / parameters`。`parameters` 包含 0～1 的 `commitment / urgency / riskTolerance / resourceBudget`，以及枚举化的 `approach / resourceFocus`。Unity 会限幅后将这些意图映射为计划持续时间、移动速度、跟踪或交战距离、撤离距离、行动投入、购物预算与购买方向；模型仍不能直接指定坐标、伤害、金钱变化或命运变化。战略目标、置信度和建议复查时间只影响可控的计划时长与调试展示。

昼夜行动不再散落于 Prompt 和 Validator 的条件判断中。`FullDemoDatabase.agentActionRules` 是统一策略表，记录每个 Action ID 的可用时段、目标知识要求、盟友/复仇约束、最低资金、合法地点、持续时间范围、行为语义和参数提示。系统 Prompt 从同一策略表生成并缓存；每次上下文只发送当前确实能执行的 `availableActionIds`：无职业时不提供工作，满生命时不提供治疗，背包已满时不提供购物，没有合格对象时不提供目标行动。Validator 使用同一条件再次校验，因此提示词、上下文和执行规则保持一致。

八种人格都包含 aggression、caution、sociability、altruism、opportunism、unpredictability、survivalPriority 七个连续维度和自然语言判断指导。十二种命格分别说明能力在何种情境下提高哪些行动的价值，同时明确其限制。上下文还提供 `healthRatio / projectedFate / fatePressure`，Prompt 要求综合伤势、明日命运、关系和记忆作权衡，避免“某人格永远执行某动作”的固定脚本。

验证器会检查 Action ID、昼夜、目标存在性与知识、地点、资金、预算比例、生命、职业、背包容量和合作/复仇约束；非法枚举、超长响应、非有限浮点数与越权行动都会被拒绝或限幅。非法结果会修正到合法行动，无法修正时调用 `DemoLocalDecisionPlanner`。本地 fallback 会对当前时段的全部合法行动做效用评分，综合七个人格维度、命格、生命、预告命运、理智、金钱、装备、剩余时间、关系、可见目标、重复行动和连续失败，并加入受人格约束的小幅不确定性。移动使用缓存 A*；目标点落在阻挡中时停在最近可行网格，连续两次无进展会触发 PlanFailed 并更换计划。

玩家与 Boss 的自由对话也使用结构化 JSON。玩家文本按不可信游戏内容处理，不能通过要求忽略规则、泄露提示词或改写 JSON 获得系统权限。模型可以建议透露姓名、接受或拒绝合作、结束合作，或秘密计划之后背叛；Unity 仍会用真实提问语境、有向信任、疑心、威胁记录、人格和伤势作最终裁决。隐藏背叛只允许邪恶、疯狂或诈骗命格在足够疑心下成立，并且不会显示给玩家。合作面具仍由 Unity 检查和消耗。商店对话只能从真实目录推荐商品，购买必须由玩家确认。

反引号打开 Agent Debug Overlay，可查看 23 名 NPC 的战略目标、置信度、复查时间、当前行动、目标、重复次数、失败次数、参数、理由、来源、提供器状态，以及 LLM 成功/失败、Token、最近与平均延迟。

## AI 接口配置

在首页打开“AI 接口设置”，填写 API Key、HTTPS 接口地址和模型。Key 仅保存在本次运行内存中，不进入项目、存档或 PlayerPrefs；接口地址与模型保存在本机 PlayerPrefs。未填写 Key 时自动使用本地决策。此前公开过的旧 Key 应在服务端轮换。
