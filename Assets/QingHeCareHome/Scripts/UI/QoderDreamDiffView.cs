using System;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Renders the Qoder Memory & Dream consolidation diff, CoW lineage,
    /// Day 7 M_base -> Day 14 Baseline vs Direction A stacked switcher (zero horizontal overflow),
    /// and blind subjective resident pull-quote.
    /// </summary>
    public sealed class QoderDreamDiffView : VisualElement
    {
        public event Action<string, string, int> OnBranchSelectionChanged;

        private readonly Label _verifiedPill;
        private readonly Button _btnDay7Base;
        private readonly Button _btnDay14Baseline;
        private readonly Button _btnDay14DirectionA;
        private readonly Label _lineageLabel;
        private readonly Label _diffSummaryLabel;
        private readonly Label _filesLabel;
        private readonly VisualElement _hunksContainer;
        private readonly Label _quoteTextLabel;
        private readonly Label _quoteCaptionLabel;
        private readonly Label _divergenceSummaryLabel;

        private AgentDreamBundle _bundle;
        private string _selectedView = "direction_a";

        public QoderDreamDiffView()
        {
            style.flexDirection = FlexDirection.Column;
            style.width = new Length(100f, LengthUnit.Percent);

            // Stacked Header + Full-Width 3-Branch Switcher (eliminates V1.0 horizontal overflow)
            VisualElement headerStack = new VisualElement();
            headerStack.AddToClassList("qh-dream-header-stack");

            VisualElement titleRow = new VisualElement();
            titleRow.AddToClassList("qh-dream-title-row");

            Label title = new Label("夜间 Dream 记忆整合 Diff");
            title.AddToClassList("qh-label-section");

            _verifiedPill = new Label("✓ CoW 谱系");
            _verifiedPill.AddToClassList("qh-dream-verified-pill");

            titleRow.Add(title);
            titleRow.Add(_verifiedPill);
            headerStack.Add(titleRow);

            VisualElement switcher = new VisualElement();
            switcher.AddToClassList("qh-segment-well");
            switcher.AddToClassList("qh-dream-switcher");

            _btnDay7Base = CreateBranchBtn("D7 M_base", "base", false);
            _btnDay14Baseline = CreateBranchBtn("D14 Baseline", "baseline", false);
            _btnDay14DirectionA = CreateBranchBtn("D14 方向 A", "direction_a", true);

            switcher.Add(_btnDay7Base);
            switcher.Add(_btnDay14Baseline);
            switcher.Add(_btnDay14DirectionA);
            headerStack.Add(switcher);
            Add(headerStack);

            _lineageLabel = new Label("Copy-on-Write 谱系：等待加载哨兵记忆…");
            _lineageLabel.AddToClassList("qh-dream-lineage");
            Add(_lineageLabel);

            // Archival Diff Card
            VisualElement diffBox = new VisualElement();
            diffBox.AddToClassList("qh-diff-box");

            _diffSummaryLabel = new Label("点击哨兵住户或护工查看 Qoder /dreams 长期记忆整合记录。");
            _diffSummaryLabel.AddToClassList("qh-diff-summary");
            diffBox.Add(_diffSummaryLabel);

            _filesLabel = new Label("变更文件：—");
            _filesLabel.AddToClassList("qh-diff-files");
            diffBox.Add(_filesLabel);

            _hunksContainer = new VisualElement();
            _hunksContainer.style.flexDirection = FlexDirection.Column;
            diffBox.Add(_hunksContainer);
            Add(diffBox);

            // Blind Subjective Resident Quote Block
            VisualElement quoteBlock = new VisualElement();
            quoteBlock.AddToClassList("qh-quote-block");

            _quoteTextLabel = new Label("“盲测访谈语录将在加载 Qoder Dream 数据后显示。”");
            _quoteTextLabel.AddToClassList("qh-quote-text");
            quoteBlock.Add(_quoteTextLabel);

            _quoteCaptionLabel = new Label("第一人称盲测半结构化访谈 · 零实验术语暴露");
            _quoteCaptionLabel.AddToClassList("qh-quote-caption");
            quoteBlock.Add(_quoteCaptionLabel);
            Add(quoteBlock);

            _divergenceSummaryLabel = new Label();
            _divergenceSummaryLabel.AddToClassList("qh-label-muted");
            _divergenceSummaryLabel.style.marginBottom = 10f;
            _divergenceSummaryLabel.style.whiteSpace = WhiteSpace.Normal;
            Add(_divergenceSummaryLabel);

            UpdateBranchButtonStyles();
        }

        public void Bind(AgentDreamBundle bundle)
        {
            _bundle = bundle;
            RefreshDisplayedBranch();
        }

        public void SetSelectedBranch(string branchKey)
        {
            if (string.IsNullOrEmpty(branchKey))
            {
                return;
            }

            _selectedView = branchKey;
            UpdateBranchButtonStyles();
            RefreshDisplayedBranch();

            if (_bundle != null)
            {
                int day = _selectedView == "base" ? 7 : 14;
                OnBranchSelectionChanged?.Invoke(_bundle.AgentId, _selectedView, day);
            }
        }

        private Button CreateBranchBtn(string text, string key, bool isLast)
        {
            Button btn = new Button(() => SetSelectedBranch(key)) { text = text };
            btn.AddToClassList("qh-segment-btn");
            if (isLast)
            {
                btn.AddToClassList("qh-segment-btn--last");
            }
            return btn;
        }

        private void UpdateBranchButtonStyles()
        {
            _btnDay7Base.EnableInClassList("qh-segment-btn--slate-active", _selectedView == "base");
            _btnDay14Baseline.EnableInClassList("qh-segment-btn--active", _selectedView == "baseline");
            _btnDay14DirectionA.EnableInClassList("qh-segment-btn--sage-active", _selectedView == "direction_a");
        }

        private void RefreshDisplayedBranch()
        {
            _hunksContainer.Clear();

            bool visit = _bundle?.LatestVisit != null || !string.IsNullOrEmpty(_bundle?.VisitStatus);
            _btnDay7Base.style.display = _btnDay14Baseline.style.display = visit ? DisplayStyle.None : DisplayStyle.Flex;
            _btnDay14DirectionA.text = visit ? "最近一次" : "D14 方向 A";
            if (_bundle == null || !_bundle.IsSentinel)
            {
                _verifiedPill.text = "非哨兵";
                _lineageLabel.text = "当前角色非 8 人哨兵队列（请选择张阿姨 / 李大爷 / 王奶奶 / 赵伯伯 / 刘爷爷 / 周奶奶 / 林梅 / 小周）";
                _diffSummaryLabel.text = "每位住户都有独立记忆。云端整理完成后可查看变化。";
                _filesLabel.text = "变更文件：—";
                _quoteTextLabel.text = "“—”";
                _quoteCaptionLabel.text = "非哨兵个体";
                _divergenceSummaryLabel.text = string.Empty;
                return;
            }

            if (visit)
            {
                var recent = _bundle.LatestVisit;
                if (!string.IsNullOrEmpty(_bundle.VisitStatus))
                {
                    _verifiedPill.text = _bundle.VisitStatus switch
                    {
                        "local" => "本地经历", "pending" => "等待整理", "dry_run" => "预算模拟",
                        "no_output" => "未写入文件", "failed" => "整理失败", "local_fallback" => "本地降级",
                        "empty" => "尚无经历", "insufficient_evidence" => "感受依据不足",
                        "foreign_or_missing_session" or "unsupported_quote" or "wrong_owner" or "unexpected_tool"
                        or "wrong_receipt" or "unexpected_file" or "unexpected_write" or "foreign_identity"
                        or "invalid_dimension" or "invalid_dimensions" or "invalid_quote" or "blinding_violation"
                        or "reused_store" => "未通过核验，已隔离", _ => "等待核验"
                    };
                    _lineageLabel.text = "住户个人记忆";
                    _diffSummaryLabel.text = _bundle.VisitExcerpt ?? "探访时会记下你们聊过的事情。";
                    _filesLabel.text = recent == null ? "" : $"上一次完成整理 · 第 {recent.Day} 天";
                    _quoteTextLabel.text = recent?.AfterExcerpt ?? "";
                    _quoteCaptionLabel.text = "";
                    _divergenceSummaryLabel.text = "";
                    if (recent != null) RenderDiffHunks(recent);
                    return;
                }
                _verifiedPill.text = _bundle.VisitSource == "qoder_cloud" ? "云端已整理" :
                    _bundle.VisitSource == "dry_run" ? "预算模拟" : "本地经历";
                _lineageLabel.text = $"第 {recent.Day} 天 · " + (_bundle.VisitSource == "qoder_cloud" ? "个人长期记忆" : "相处记录");
                _diffSummaryLabel.text = recent.DiffSummary;
                _filesLabel.text = string.Join(" · ", recent.FilesTouched ?? Array.Empty<string>());
                _quoteTextLabel.text = recent.AfterExcerpt ?? "";
                _quoteCaptionLabel.text = "本次记忆";
                _divergenceSummaryLabel.text = "";
                RenderDiffHunks(recent);
                return;
            }
            DreamConsolidationData record = ResolveSelectedRecord();
            _verifiedPill.text = record == null ? "待整理" : "实验回放";

            if (record != null)
            {
                string parentId = string.IsNullOrEmpty(record.ParentMemoryStoreId) ? "root" : record.ParentMemoryStoreId;
                _lineageLabel.text = $"谱系：{parentId} → {record.NewMemoryStoreId}";
                _diffSummaryLabel.text = string.IsNullOrEmpty(record.DiffSummary) ? "—" : record.DiffSummary;
                _filesLabel.text = record.FilesTouched != null && record.FilesTouched.Length > 0
                    ? "变更记忆文件：" + string.Join(", ", record.FilesTouched)
                    : "变更记忆文件：—";

                RenderDiffHunks(record);
            }
            else
            {
                _lineageLabel.text = $"共享基线：{_bundle.BaseMemoryStoreId}";
                _diffSummaryLabel.text = "该分支尚无整合记录。";
                _filesLabel.text = "变更文件：—";
            }

            string quote = _selectedView == "baseline" ? _bundle.BaselineQuote : _bundle.DirectionAQuote;
            if (string.IsNullOrWhiteSpace(quote))
            {
                quote = "暂未录入该分支访谈语录。";
            }

            _quoteTextLabel.text = $"“{quote}”";
            string branchLabel = _selectedView == "baseline"
                ? "Day 14 Baseline 分支盲测主观陈述"
                : (_selectedView == "base" ? "Day 7 共享 M_base 基线阶段" : "Day 14 方向 A 分支盲测主观陈述");
            _quoteCaptionLabel.text = $"{_bundle.Name} · {branchLabel}";
            _divergenceSummaryLabel.text = _bundle.NarrativeDivergenceSummary ?? string.Empty;
        }

        private DreamConsolidationData ResolveSelectedRecord()
        {
            switch (_selectedView)
            {
                case "base":
                    return _bundle.Day7Base ?? _bundle.Day3Base;
                case "baseline":
                    return _bundle.Day14Baseline ?? _bundle.Day7Base;
                default:
                    return _bundle.Day14DirectionA ?? _bundle.Day7Base;
            }
        }

        private void RenderDiffHunks(DreamConsolidationData record)
        {
            if (record.DiffHunks != null && record.DiffHunks.Count > 0)
            {
                int maxHunks = Math.Min(record.DiffHunks.Count, 3);
                for (int i = 0; i < maxHunks; i++)
                {
                    DreamDiffHunkData hunk = record.DiffHunks[i];
                    if (hunk.RemovedLines != null)
                    {
                        foreach (string line in hunk.RemovedLines)
                        {
                            Label removed = new Label(line);
                            removed.AddToClassList("qh-diff-removed");
                            _hunksContainer.Add(removed);
                        }
                    }

                    if (hunk.AddedLines != null)
                    {
                        foreach (string line in hunk.AddedLines)
                        {
                            Label added = new Label(line);
                            added.AddToClassList("qh-diff-added");
                            _hunksContainer.Add(added);
                        }
                    }
                }
                return;
            }

            if (!string.IsNullOrWhiteSpace(record.BeforeExcerpt))
            {
                Label before = new Label("- " + record.BeforeExcerpt);
                before.AddToClassList("qh-diff-removed");
                _hunksContainer.Add(before);
            }

            if (!string.IsNullOrWhiteSpace(record.AfterExcerpt))
            {
                Label after = new Label("+ " + record.AfterExcerpt);
                after.AddToClassList("qh-diff-added");
                _hunksContainer.Add(after);
            }
        }
    }
}
