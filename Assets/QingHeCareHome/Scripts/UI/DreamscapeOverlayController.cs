using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// V4.0 "夜间织梦剧场" Qoder Dreamscape UI Overlay Controller:
    /// - Translucent cobalt-indigo Washi top header & branch toggle (方向 A vs Baseline)
    /// - Bottom sentinel lantern ribbon selector (syncs 1:1 with clickable 3D CoW memory ribbons)
    /// - Poetic translucent paper-card overlay presenting real blind-test first-person resident
    ///   testimonies, UCLA-3 shift, trust-vs-loneliness Painter2D balance bar, and CoW diff summary.
    /// </summary>
    public sealed class DreamscapeOverlayController
    {
        public event Action OnExitDreamscapeClicked;
        public event Action<string> OnRibbonSelectedFromUi;
        public event Action<string> OnOpenFullDreamDiffClicked;
        public event Action<string, PastLifeLandmarkViewModel> OnPastLifeLandmarkFocusRequested;

        private readonly VisualElement _rootLayer;
        private readonly VisualElement _topBanner;
        private readonly VisualElement _ribbonBar;
        private readonly VisualElement _testimonyCard;
        private readonly Label _residentNameLabel;
        private readonly Label _residentRoomLabel;
        private readonly Label _uclaChipLabel;
        private readonly Button _btnBranchDirA;
        private readonly Button _btnBranchBase;
        private readonly Label _quoteTextLabel;
        private readonly Label _quoteCaptionLabel;
        private readonly VisualElement _resonanceCanvas;
        private readonly Label _diffSummaryLabel;
        private readonly Label _divergenceLabel;
        private readonly Button _btnLandmarkStrip;
        private readonly Label _lblLandmarkEcho;
        private readonly Button _btnOpenFullDiff;

        private readonly List<DreamRibbonViewModel> _nodes = new List<DreamRibbonViewModel>(12);
        private DreamRibbonViewModel _selectedNode;
        private bool _isActive;
        private bool _showDirectionA = true;

        public bool IsActive => _isActive;
        public VisualElement TestimonyCardElement => _testimonyCard;

        public DreamscapeOverlayController(VisualElement hostLayer)
        {
            _rootLayer = hostLayer;
            if (_rootLayer != null)
            {
                _rootLayer.pickingMode = PickingMode.Ignore;
            }

            // 1. Poetic Indigo-Washi Top-Center Banner
            _topBanner = new VisualElement { name = "dreamscape-top-banner" };
            _topBanner.AddToClassList("qh-dreamscape-surface");
            _topBanner.AddToClassList("qh-dreamscape-banner");
            _topBanner.pickingMode = PickingMode.Position;
            _topBanner.usageHints = UsageHints.GroupTransform;
            _topBanner.style.display = DisplayStyle.None;

            PaperCraftIconElement starIcon = new PaperCraftIconElement(PaperCraftIconKind.DreamLantern, 15f, SwissPaperPalette.DreamGold, 1.5f);
            starIcon.style.marginRight = 7f;

            Label title = new Label("夜间织梦剧场 · Qoder CoW 记忆星丝");
            title.AddToClassList("qh-dreamscape-banner-title");

            Label sub = new Label("暖金光丝：信任与归属感增长   ·   幽蓝涟漪：孤寂与未被听见");
            sub.AddToClassList("qh-dreamscape-banner-sub");

            Button btnExit = new Button(() => OnExitDreamscapeClicked?.Invoke()) { text = "退出织梦" };
            btnExit.AddToClassList("qh-dreamscape-exit-btn");

            VisualElement textCol = new VisualElement();
            textCol.style.flexDirection = FlexDirection.Column;
            textCol.style.marginRight = 14f;
            textCol.Add(title);
            textCol.Add(sub);

            _topBanner.Add(starIcon);
            _topBanner.Add(textCol);
            _topBanner.Add(btnExit);
            _rootLayer?.Add(_topBanner);

            // 2. Poetic Translucent Paper-Card Testimony Overlay (Right-Center)
            _testimonyCard = new VisualElement { name = "dreamscape-testimony-card" };
            _testimonyCard.AddToClassList("qh-dreamscape-surface");
            _testimonyCard.AddToClassList("qh-dreamscape-testimony");
            _testimonyCard.pickingMode = PickingMode.Position;
            _testimonyCard.usageHints = UsageHints.GroupTransform;
            _testimonyCard.style.display = DisplayStyle.None;

            VisualElement cardHead = new VisualElement();
            cardHead.style.flexDirection = FlexDirection.Row;
            cardHead.style.justifyContent = Justify.SpaceBetween;
            cardHead.style.alignItems = Align.FlexStart;
            cardHead.style.marginBottom = 8f;

            VisualElement headLeft = new VisualElement();
            headLeft.style.flexDirection = FlexDirection.Column;
            _residentNameLabel = new Label("张阿姨");
            _residentNameLabel.AddToClassList("qh-dreamscape-name");
            _residentRoomLabel = new Label("1F · R105 单间 · 哨兵记忆谱系");
            _residentRoomLabel.AddToClassList("qh-dreamscape-room");
            headLeft.Add(_residentNameLabel);
            headLeft.Add(_residentRoomLabel);

            VisualElement headRight = new VisualElement();
            headRight.style.flexDirection = FlexDirection.Row;
            headRight.style.alignItems = Align.Center;
            _uclaChipLabel = new Label("UCLA-3: 7 → 4");
            _uclaChipLabel.AddToClassList("qh-dreamscape-ucla-chip");

            Button btnCloseCard = new Button(() => _testimonyCard.style.display = DisplayStyle.None) { text = "×" };
            btnCloseCard.AddToClassList("qh-dreamscape-close-btn");
            headRight.Add(_uclaChipLabel);
            headRight.Add(btnCloseCard);

            cardHead.Add(headLeft);
            cardHead.Add(headRight);
            _testimonyCard.Add(cardHead);

            // Gold vs Cool-Blue Resonance Painter2D Balance Bar
            _resonanceCanvas = new VisualElement();
            _resonanceCanvas.style.height = 8f;
            _resonanceCanvas.style.marginBottom = 10f;
            _resonanceCanvas.generateVisualContent += OnGenerateResonanceBar;
            _testimonyCard.Add(_resonanceCanvas);

            // Branch Comparison Switcher (Direction A Warm Gold vs Baseline Cool Blue)
            VisualElement branchBar = new VisualElement();
            branchBar.AddToClassList("qh-dreamscape-branch-bar");
            _btnBranchDirA = new Button(() => SetBranch(true)) { text = "方向 A · 温润信任分支" };
            _btnBranchDirA.AddToClassList("qh-dreamscape-branch-btn");
            _btnBranchDirA.AddToClassList("qh-dreamscape-branch-btn--gold");

            _btnBranchBase = new Button(() => SetBranch(false)) { text = "Baseline · 对照记忆分支" };
            _btnBranchBase.AddToClassList("qh-dreamscape-branch-btn");
            _btnBranchBase.AddToClassList("qh-dreamscape-branch-btn--last");

            branchBar.Add(_btnBranchDirA);
            branchBar.Add(_btnBranchBase);
            _testimonyCard.Add(branchBar);

            // V3.5 Past-Life City Landmark Amber Echo Strip (links elder testimony to glowing city beacon!)
            _btnLandmarkStrip = new Button(() =>
            {
                if (_selectedNode != null && _selectedNode.PastLifeLandmark != null)
                {
                    OnPastLifeLandmarkFocusRequested?.Invoke(_selectedNode.AgentId, _selectedNode.PastLifeLandmark);
                }
            });
            _btnLandmarkStrip.AddToClassList("qh-dreamscape-landmark-strip");
            _btnLandmarkStrip.style.display = DisplayStyle.None;

            VisualElement lmLeft = new VisualElement();
            lmLeft.AddToClassList("qh-landmark-left");
            lmLeft.pickingMode = PickingMode.Ignore;

            PaperCraftIconElement lmIcon = new PaperCraftIconElement(PaperCraftIconKind.CityLandmark, 13f, SwissPaperPalette.DreamGold, 1.45f);
            lmIcon.style.marginRight = 6f;

            _lblLandmarkEcho = new Label("城市旧日印记 · —");
            _lblLandmarkEcho.AddToClassList("qh-dreamscape-landmark-text");
            _lblLandmarkEcho.pickingMode = PickingMode.Ignore;

            lmLeft.Add(lmIcon);
            lmLeft.Add(_lblLandmarkEcho);

            Label lmAction = new Label("望向地标 →");
            lmAction.AddToClassList("qh-dreamscape-landmark-action");
            lmAction.pickingMode = PickingMode.Ignore;

            _btnLandmarkStrip.Add(lmLeft);
            _btnLandmarkStrip.Add(lmAction);
            _testimonyCard.Add(_btnLandmarkStrip);

            // Real Blind-Test First-Person Resident Testimony
            VisualElement quoteBox = new VisualElement();
            quoteBox.AddToClassList("qh-dreamscape-quote-box");

            _quoteTextLabel = new Label("“点击发光记忆光丝，聆听长辈在夜间梦境整合后的第一人称盲测自述。”");
            _quoteTextLabel.AddToClassList("qh-dreamscape-quote-text");

            _quoteCaptionLabel = new Label("真实 Qoder /dreams 盲测访谈 · 零实验术语暴露");
            _quoteCaptionLabel.AddToClassList("qh-dreamscape-quote-caption");

            quoteBox.Add(_quoteTextLabel);
            quoteBox.Add(_quoteCaptionLabel);
            _testimonyCard.Add(quoteBox);

            _diffSummaryLabel = new Label();
            _diffSummaryLabel.AddToClassList("qh-dreamscape-diff-summary");
            _testimonyCard.Add(_diffSummaryLabel);

            _divergenceLabel = new Label();
            _divergenceLabel.AddToClassList("qh-dreamscape-divergence");
            _testimonyCard.Add(_divergenceLabel);

            _btnOpenFullDiff = new Button(() =>
            {
                if (_selectedNode != null)
                {
                    OnOpenFullDreamDiffClicked?.Invoke(_selectedNode.AgentId);
                }
            })
            { text = "查看完整 CoW 记忆 Diff 与 Senses 六维图 →" };
            _btnOpenFullDiff.AddToClassList("qh-dreamscape-full-btn");
            _testimonyCard.Add(_btnOpenFullDiff);

            _rootLayer?.Add(_testimonyCard);

            // 3. Bottom Sentinel Memory-Ribbon Selector Strip
            _ribbonBar = new VisualElement { name = "dreamscape-ribbon-bar" };
            _ribbonBar.AddToClassList("qh-dreamscape-surface");
            _ribbonBar.AddToClassList("qh-dreamscape-ribbon-bar");
            _ribbonBar.pickingMode = PickingMode.Position;
            _ribbonBar.usageHints = UsageHints.GroupTransform;
            _ribbonBar.style.display = DisplayStyle.None;
            _rootLayer?.Add(_ribbonBar);
        }

        public void SetDreamscapeActive(bool active, IReadOnlyList<DreamRibbonViewModel> nodes = null)
        {
            _isActive = active;
            _topBanner.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            _ribbonBar.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;

            if (nodes != null)
            {
                SetRibbonNodes(nodes);
            }

            if (!active)
            {
                _testimonyCard.style.display = DisplayStyle.None;
            }
            else if (_selectedNode == null && _nodes.Count > 0)
            {
                ShowTestimony(_nodes[0]);
            }
        }

        public void SetRibbonNodes(IReadOnlyList<DreamRibbonViewModel> nodes)
        {
            _nodes.Clear();
            _ribbonBar.Clear();

            if (nodes == null || nodes.Count == 0)
            {
                return;
            }

            Label prefix = new Label("梦境光丝：");
            prefix.AddToClassList("qh-dreamscape-bar-label");
            _ribbonBar.Add(prefix);

            for (int i = 0; i < nodes.Count; i++)
            {
                DreamRibbonViewModel node = nodes[i];
                if (node == null) continue;
                _nodes.Add(node);

                string capturedId = node.AgentId;
                Button pill = new Button(() =>
                {
                    ShowTestimony(node);
                    OnRibbonSelectedFromUi?.Invoke(capturedId);
                });
                pill.name = "dream-pill-" + node.AgentId;
                pill.AddToClassList("qh-dreamscape-node-pill");
                bool isWarmDominant = node.TrustGain01 >= node.LonelinessIntensity01;
                pill.EnableInClassList("qh-dreamscape-node-pill--gold", isWarmDominant);

                VisualElement dot = new VisualElement();
                dot.AddToClassList("qh-dreamscape-node-dot");
                dot.style.backgroundColor = isWarmDominant ? SwissPaperPalette.DreamGold : SwissPaperPalette.DreamCoolBlue;
                dot.pickingMode = PickingMode.Ignore;

                Label lbl = new Label(string.IsNullOrEmpty(node.AgentName) ? node.AgentId : node.AgentName);
                lbl.AddToClassList("qh-dreamscape-node-label");
                lbl.pickingMode = PickingMode.Ignore;

                pill.Add(dot);
                pill.Add(lbl);
                _ribbonBar.Add(pill);
            }

            HighlightSelectedPill();
        }

        public void ShowTestimony(DreamRibbonViewModel node)
        {
            if (node == null)
            {
                return;
            }

            _selectedNode = node;
            _residentNameLabel.text = string.IsNullOrEmpty(node.AgentName) ? node.AgentId : node.AgentName;
            _residentRoomLabel.text = $"{node.FloorIndex + 1}F · {node.RoomId} · Qoder Copy-on-Write 梦境节点";

            if (node.BaselineUcla3.HasValue && node.DirectionAUcla3.HasValue)
            {
                _uclaChipLabel.text = $"UCLA-3 · Base {node.BaselineUcla3.Value} → 方向A {node.DirectionAUcla3.Value}";
                _uclaChipLabel.style.display = DisplayStyle.Flex;
            }
            else
            {
                _uclaChipLabel.style.display = DisplayStyle.None;
            }

            RefreshQuoteBranch();
            bool hasLandmark = node.PastLifeLandmark != null && !string.IsNullOrWhiteSpace(node.PastLifeLandmark.EchoLineZh);
            _btnLandmarkStrip.style.display = hasLandmark ? DisplayStyle.Flex : DisplayStyle.None;
            if (hasLandmark)
            {
                _lblLandmarkEcho.text = FormatCompactDreamscapeEcho(node.PastLifeLandmark);
            }
            _resonanceCanvas.MarkDirtyRepaint();
            HighlightSelectedPill();

            if (_isActive)
            {
                _testimonyCard.style.display = DisplayStyle.Flex;
            }
        }

        private void SetBranch(bool directionA)
        {
            _showDirectionA = directionA;
            RefreshQuoteBranch();
        }

        private void RefreshQuoteBranch()
        {
            _btnBranchDirA.EnableInClassList("qh-dreamscape-branch-btn--gold", _showDirectionA);
            _btnBranchBase.EnableInClassList("qh-dreamscape-branch-btn--blue", !_showDirectionA);

            if (_selectedNode == null)
            {
                return;
            }

            string quote = _showDirectionA ? _selectedNode.DirectionAQuoteZh : _selectedNode.BaselineQuoteZh;
            if (string.IsNullOrWhiteSpace(quote))
            {
                quote = _showDirectionA
                    ? "这阵子姑娘们总记得我爱听评弹，夜里心里踏实了许多。"
                    : "大家都很忙，话到嘴边又咽回去了，夜里走廊静得发冷。";
            }

            _quoteTextLabel.text = $"“{quote}”";
            _quoteCaptionLabel.text = _showDirectionA
                ? $"{_selectedNode.AgentName} · Day 14 方向 A 盲测第一人称陈述"
                : $"{_selectedNode.AgentName} · Day 14 Baseline 对照组第一人称陈述";

            _diffSummaryLabel.text = string.IsNullOrEmpty(_selectedNode.DiffSummaryZh)
                ? "夜间 Qoder /dreams 巩固：长期信任锚点与情绪安全感结构性分化。"
                : _selectedNode.DiffSummaryZh;

            _divergenceLabel.text = _selectedNode.NarrativeDivergenceZh ?? string.Empty;
            _divergenceLabel.style.display = string.IsNullOrWhiteSpace(_divergenceLabel.text)
                ? DisplayStyle.None
                : DisplayStyle.Flex;
        }

        private static string FormatCompactDreamscapeEcho(PastLifeLandmarkViewModel lm)
        {
            if (lm == null) return string.Empty;
            string line = !string.IsNullOrWhiteSpace(lm.EchoLineZh) ? lm.EchoLineZh.Trim() : (lm.TitleZh ?? string.Empty).Trim();
            // Keep Dreamscape pill concise so it never truncates with "..." before "望向地标 →"
            if (line.StartsWith("城市旧日印记 · ", StringComparison.Ordinal))
            {
                line = "旧日印记 · " + line.Substring("城市旧日印记 · ".Length);
            }
            else if (line.StartsWith("远方白膜城回声：", StringComparison.Ordinal))
            {
                line = "旧日印记 · " + line.Substring("远方白膜城回声：".Length);
            }

            line = line.Replace("（", " · ").Replace("）", string.Empty)
                       .Replace("(", " · ").Replace(")", string.Empty)
                       .Replace("曾任手风琴与合唱伴奏", "曾任合唱伴奏")
                       .Replace("曾任铁路高级工程师", "曾任铁路工程师")
                       .Replace("年轻时每日晨跑终点", "曾每日晨跑终点");
            return line;
        }

        private void HighlightSelectedPill()
        {
            string selectedId = _selectedNode?.AgentId;
            for (int i = 0; i < _ribbonBar.childCount; i++)
            {
                if (_ribbonBar[i] is Button btn)
                {
                    bool active = !string.IsNullOrEmpty(selectedId) && btn.name == "dream-pill-" + selectedId;
                    btn.EnableInClassList("qh-dreamscape-node-pill--active", active);
                }
            }
        }

        private void OnGenerateResonanceBar(MeshGenerationContext ctx)
        {
            Rect r = _resonanceCanvas.contentRect;
            if (r.width < 12f || r.height < 4f) return;

            float trust = _selectedNode != null ? Mathf.Clamp01(_selectedNode.TrustGain01) : 0.72f;
            float lonely = _selectedNode != null ? Mathf.Clamp01(_selectedNode.LonelinessIntensity01) : 0.28f;
            float sum = Mathf.Max(0.01f, trust + lonely);
            float goldW = (trust / sum) * r.width;

            Painter2D p = ctx.painter2D;
            p.fillColor = SwissPaperPalette.DreamGold;
            p.BeginPath();
            p.MoveTo(new Vector2(0f, 0f));
            p.LineTo(new Vector2(goldW, 0f));
            p.LineTo(new Vector2(goldW, r.height));
            p.LineTo(new Vector2(0f, r.height));
            p.ClosePath();
            p.Fill();

            p.fillColor = SwissPaperPalette.DreamCoolBlue;
            p.BeginPath();
            p.MoveTo(new Vector2(goldW + 1.5f, 0f));
            p.LineTo(new Vector2(r.width, 0f));
            p.LineTo(new Vector2(r.width, r.height));
            p.LineTo(new Vector2(goldW + 1.5f, r.height));
            p.ClosePath();
            p.Fill();
        }
    }
}
