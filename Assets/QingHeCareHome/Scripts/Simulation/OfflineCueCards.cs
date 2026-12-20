using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    internal static class OfflineCueCards
    {
        internal static CueCardDto ForResident(AgentStaticDto person, int index)
        {
            switch (person.agent_id)
            {
                case "RES_01":
                    return new CueCardDto
                    {
                        memory_card_id = "CARD_RES_01", preferred_name = "张阿姨",
                        biographical_anchors = new[] { "退休小学语文老师，教书三十五年", "喜爱宋词与毛笔字" },
                        soothing_topics = new[] { "以前教过的学生近况", "书法和梅兰竹菊", "老家的桂花糕" },
                        communication_taboos = new[] { "不要当众催促", "忌用哄小孩口吻" },
                        care_preferences = "穿衣前先轻声说明步骤，偏好温水洗脸"
                    };
                case "RES_02":
                    return new CueCardDto
                    {
                        memory_card_id = "CARD_RES_02", preferred_name = "李大爷",
                        biographical_anchors = new[] { "铁路机务段退休高级工程师", "爱听京剧老生选段" },
                        soothing_topics = new[] { "年轻时修铁路的经历", "京剧《空城计》", "天气与节气变化" },
                        communication_taboos = new[] { "忌突然掀开被子", "不要直接命令式打断" },
                        care_preferences = "起身需先扶稳床沿坐半分钟，再慢慢站立"
                    };
                case "RES_03":
                    return new CueCardDto
                    {
                        memory_card_id = "CARD_RES_03", preferred_name = "王奶奶",
                        biographical_anchors = new[] { "纺织厂劳模，巧手会织毛衣", "外孙在大学读工科" },
                        soothing_topics = new[] { "织毛衣花样", "外孙学校趣事", "阳台的绿萝" },
                        communication_taboos = new[] { "忌嫌弃动作慢", "忌大声喊叫" },
                        care_preferences = "怕冷，洗漱时先备好干毛巾保暖肩背"
                    };
                case "RES_04":
                    return new CueCardDto
                    {
                        memory_card_id = "CARD_RES_04", preferred_name = "赵伯伯",
                        biographical_anchors = new[] { "军转干部，喜欢下象棋和听新闻", "年轻时爱跑长跑" },
                        soothing_topics = new[] { "象棋残局", "部队老战友故事", "今日新闻时事" },
                        communication_taboos = new[] { "忌居高临下代劳", "尊重其独立尝试意愿" },
                        care_preferences = "尽量让老人自己拿勺子和扣纽扣，必要时轻扶手肘"
                    };
                case "RES_06":
                    return new CueCardDto
                    {
                        memory_card_id = "CARD_RES_06", preferred_name = "刘爷爷",
                        biographical_anchors = new[] { "木工师傅，曾做过传统榫卯家具", "喜欢听评书" },
                        soothing_topics = new[] { "木工手艺", "单田芳评书", "老街坊旧事" },
                        communication_taboos = new[] { "忌不打招呼直接触碰肩膀", "忌同时提多个要求" },
                        care_preferences = "一次只给一个简单清晰的动作提示"
                    };
                case "RES_07":
                    return new CueCardDto
                    {
                        memory_card_id = "CARD_RES_07", preferred_name = "周奶奶",
                        biographical_anchors = new[] { "中学音乐教师，会弹手风琴", "爱听经典老歌" },
                        soothing_topics = new[] { "年轻时合唱团演出", "《茉莉花》旋律", "女儿周末带的点心" },
                        communication_taboos = new[] { "忌忽略老人正在说的话", "忌在旁边急躁催促" },
                        care_preferences = "沟通时保持平视眼神接触，适当轻拍手背安抚"
                    };
                case "RES_05": return Card(person, "电影院放映员，听到开场铃会下意识摸口袋里的表", "旧胶片换卷的声音", "别突然把屋里灯关掉", "关灯前先说一声，留一盏能看见门的小灯");
                case "RES_08": return Card(person, "渡口售票员，认得上下游每个小站的旧地名", "雾天第一班渡船", "不要隔着走廊远远喊话", "面对面说慢一点，把当天的时间写在便笺上");
                case "RES_09": return Card(person, "修伞匠，靠指腹就能分辨松掉的是哪根伞骨", "给邻居换油纸伞面", "不要替他把手里的旧物收走", "询问后再碰工具盒，让他自己放回原位");
                case "RES_10": return Card(person, "街道食堂掌勺，记得每到腊八谁家送来第一把豆子", "腊八粥里的红豆和枣", "别拿饭量跟别人比较", "盛小半碗，添饭前先问喜不喜欢");
                case "RES_11": return Card(person, "河道水尺记录员，曾沿堤抄下二十多年的汛期水位", "夏雨过后的河岸刻度", "不要追问具体年月作考题", "聊老地名时顺着故事听，等她自己说完");
                case "RES_12": return Card(person, "照相馆暗房师傅，给三代街坊洗过合家照", "显影盆里浮出的第一张照片", "不要在陌生人面前翻私家照片", "先指给她相册位置，翻哪一页由她决定");
                case "RES_13": return Card(person, "做过三十年校医，兜里常备干净手帕", "早操结束后操场上的铃声", "别用命令式口吻叫她服从", "先解释动作目的，递手帕时放到可见处");
                case "RES_14": return Card(person, "修钟表出身，喜欢听台钟到整点的报时声", "把走慢的挂钟调回正点", "别当众纠正她报错的时间", "午睡后用挂钟和窗外光线一起提示时段");
                case "RES_15": return Card(person, "缝纫组师傅，能用边角料给小孩缝布书包", "旧缝纫机和靛蓝碎花布", "别大声嫌她手抖", "把松软布料放在桌面让她自己摸一摸");
                case "RES_16": return Card(person, "乡镇电工，爱说春晚那天全街第一次亮灯", "除夕夜修好巷口路灯", "避免从身后碰肩提醒", "从前方走近，先叫名字再示意下一步");
                case "RES_17": return Card(person, "书店理货员，习惯用借书卡折出小纸船", "有铅笔批注的旧诗集", "不要催着马上回答开放式问题", "给两个具体选项并留足停顿");
                case "RES_18": return Card(person, "市园林队育苗员，把嫁接的桂花亲手种在旧院墙边", "秋天第一阵桂花香", "不要未经同意移走窗台植物", "把喷壶放在顺手一侧，提醒少量浇水");
                case "RES_19": return Card(person, "做过船模，手边总有一块没打磨完的桐木", "手工船模和下水那一刻", "别把兴趣叫成小孩子的玩意儿", "允许他先收好手里的东西再做护理");
                case "RES_20": return Card(person, "糕团铺账房，最熟悉门口木牌翻到售罄的响声", "第一笼刚蒸好的定胜糕", "别在人多时追问家庭消息", "找安静角落询问，等他说可以再继续");
                case "RES_21": return Card(person, "民乐团二胡手，习惯给同伴起弓前打一点拍子", "熟悉的二胡慢板", "不要从旁突然调高收音机音量", "先问是否想听琴，音量从最低慢慢加");
                case "RES_22": return Card(person, "陶瓷厂画坯工，画细线时手腕从不压在坯上", "青瓷坯上第一笔荷叶纹", "别在她专注时急着挪动桌子", "要移动桌椅时先让她看见你的手");
                case "RES_23": return Card(person, "公交调度员，擅长替晚归的工人留最后一班车", "旧车票背面的线路图", "别一连报很多地点让他记", "每次只报下一站，允许他用手指确认");
                case "RES_24": return Card(person, "给社区养蜂队管器具，春天总先去看油菜有没有开", "菜花田边的蜂箱", "不要用受惊的语气说他忘了", "忘记时换成熟悉物件提示，不反复提问");
                case "RES_25": return Card(person, "修自行车师傅，爱听刚上油的链条空转", "夏夜路边给学生补胎", "别直接拿走椅边的随身包", "先等他自己合上包，再问是否需要帮忙");
                case "RES_26": return Card(person, "青河饭店面点工，揉面时会边数边哼小调", "春节前捏的白兔面馒头", "避免在人前评论她记不牢", "并排坐着示范一个动作，再让她试");
                case "RES_27": return Card(person, "做过水文站气象观测，爱把云多的一天画在本子上", "晨雾散开前的云图", "不要把想象和记错当众拆穿", "可以问他看见什么，再谈共同看见的景物");
                case "RES_28": return Card(person, "皮影班负责雕刀和灯箱，习惯给演完的影偶裹上薄布", "幕后灯一亮时的皮影", "别没打招呼从侧面伸手扶他", "先用声音问候，再请他选愿意扶哪只手");
                case "RES_29": return Card(person, "港口仓库保管员，会用旧搪瓷杯给晚班同事泡茶", "夜班交接时的一杯茉莉花茶", "不要在她说话时打断换话题", "等她落下一句再回答，茶杯放到视线内");
                case "RES_30": return Card(person, "图书馆儿童阅览室管理员，常替小读者修补连环画", "旧书页里夹着的梧桐叶书签", "别以考问的口气要求复述", "先聊一幅图，不要求完整回忆，留好合书的时间");
                default:
                    return Card(person, "退休后喜欢沿河散步", "河边的旧桥", "请先打招呼", "先轻声询问，再协助起身");
            }
        }

        private static CueCardDto Card(AgentStaticDto person, string biography, string topic, string taboo, string preference)
        {
            return new CueCardDto
            {
                memory_card_id = "CARD_" + person.agent_id, preferred_name = person.name,
                biographical_anchors = new[] { biography }, soothing_topics = new[] { topic },
                communication_taboos = new[] { taboo }, care_preferences = preference
            };
        }
    }
}
