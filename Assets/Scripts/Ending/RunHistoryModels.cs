using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectShrink.Ending
{
    [Serializable]
    public class MapRunStat
    {
        public int mapNumber;
        public string sceneName;
        public string mapDisplayName;
        public float timeSpentSeconds;
        public bool visited;
        public bool completed;
        public int deathsInMap;
    }

    [Serializable]
    public class UsedItemStat
    {
        public string itemId;
        public string itemName;
        public int useCount;
    }

    [Serializable]
    public class RunRecord
    {
        public string runId;
        public string accountId;
        public string accountName;
        public string startedAtIso;
        public string endedAtIso;
        public string endedAtDisplay;

        public bool isVictory;
        public bool isTimeout;
        public int endingNumber; // 1..4 = Ending, 0 = Game Over (Độc 100% hoặc Hết giờ)
        public string endingId;
        public string endingTitle;
        public string endingSubtitle;
        public string endingSummary;

        public float totalDurationSeconds;
        public float countdownLimitSeconds;
        public float remainingCountdownSeconds;
        public float map7DurationSeconds;
        public float finalPoisonPercent;
        public int remainingLives;
        public int deathCount;
        public int enemiesDefeated;
        public float remainingHp;
        public float maxHp;

        public bool hasResearchUsb;
        public bool usedGiantAntidote;
        public string rankGrade;

        public List<MapRunStat> mapStats = new List<MapRunStat>();
        public List<UsedItemStat> usedItems = new List<UsedItemStat>();
    }

    [Serializable]
    public class RunHistoryCollection
    {
        public List<RunRecord> runs = new List<RunRecord>();
    }

    public class EndingSlidePage
    {
        public string chapterTag;
        public string headline;
        public string bodyText;
        public string sceneNote;
    }

    public class EndingPresentationData
    {
        public int endingNumber;
        public string endingId;
        public string badgeText;
        public string title;
        public string subtitle;
        public string epilogueQuote;
        public Color primaryAccent;
        public Color secondaryAccent;
        public Color bgTint;
        public EndingSlidePage[] slides;
    }

    /// <summary>
    /// Kho nội dung cốt truyện & màu sắc trình chiếu riêng biệt cho 4 Ending (và bản tóm tắt Game Over).
    /// </summary>
    public static class EndingCatalog
    {
        public static EndingPresentationData GetPresentationData(int endingNumber)
        {
            switch (endingNumber)
            {
                case 1:
                    return new EndingPresentationData
                    {
                        endingNumber = 1,
                        endingId = "ENDING_1_TRUE",
                        badgeText = "ENDING 1 / 4  •  TRUE ENDING",
                        title = "KẾT CỤC HOÀN HẢO (TRUE ENDING)",
                        subtitle = "Giải mã trọn vẹn Dự Án Thu Nhỏ & Phục hồi cơ thể nguyên bản",
                        epilogueQuote = "\"Sự thật được phơi bày, độc tố hoàn toàn tiêu tan — bạn trở về ánh sáng như chưa từng khuất phục.\"",
                        primaryAccent = new Color(1.00f, 0.85f, 0.28f, 1f),
                        secondaryAccent = new Color(0.24f, 0.92f, 0.96f, 1f),
                        bgTint = new Color(0.05f, 0.09f, 0.14f, 0.98f),
                        slides = new[]
                        {
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI I  •  THANH TẨY ĐỘC TỐ",
                                headline = "Hòa quyện Thuốc Giải Độc Hóa Lớn & Tia Lượng Tử",
                                bodyText = "Khi 3 Trạm Năng Lượng đồng loạt phóng xung vào buồng Máy Phục Hồi, hoạt chất trong Thuốc Giải Độc Hóa Lớn cộng hưởng cùng cột sáng lượng tử, trung hòa triệt để từng phân tử độc cuối cùng còn sót lại trong máu.",
                                sceneNote = "Trạng thái cơ thể: 0% Độc tố  •  Kích thước 100% nguyên bản"
                            },
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI II  •  ÁNH SÁNG SỰ THẬT",
                                headline = "Giải mã toàn bộ dữ liệu từ USB Tối Mật",
                                bodyText = "Chiếc USB Dữ Liệu Nghiên Cứu thu được sau trận chiến với Thủ Lĩnh Đột Biến chứa đầy đủ hồ sơ thử nghiệm phi pháp của Black Core Bio-Lab, nhật ký thu nhỏ sinh học và danh sách những người đứng sau dự án.",
                                sceneNote = "Bằng chứng thu giữ: USB Dữ Liệu Nghiên Cứu (1/1)"
                            },
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI III  •  TRỞ VỀ TOÀN VẸN",
                                headline = "Thoát khỏi Phòng Lõi kịp thời với thể trạng tốt nhất",
                                bodyText = "Cửa thoát hiểm khu vực lõi mở ra dưới ánh nắng bình minh. Bạn mang theo trọn vẹn bằng chứng ra ngoài ánh sáng, khép lại cơn ác mộng Black Core mà không để lại bất kỳ di chứng sinh học nào.",
                                sceneNote = "Đạt chuẩn True Ending: Đủ USB • Đã uống Thuốc Hóa Lớn • Độc ≤ 50% • ≥ 2 mạng • ≤ 10 phút"
                            }
                        }
                    };

                case 2:
                    return new EndingPresentationData
                    {
                        endingNumber = 2,
                        endingId = "ENDING_2_ANTIDOTE_SURVIVAL",
                        badgeText = "ENDING 2 / 4  •  ANTIDOTE SURVIVAL",
                        title = "SỐNG SÓT TRỞ VỀ (ANTIDOTE SURVIVAL)",
                        subtitle = "Cơ thể đã hóa lớn an toàn nhưng vẫn còn ẩn số chưa giải mã",
                        epilogueQuote = "\"Bạn đã giành lại hình hài con người, dù cánh cửa sự thật về Black Core vẫn còn khép hờ.\"",
                        primaryAccent = new Color(0.24f, 0.88f, 0.64f, 1f),
                        secondaryAccent = new Color(0.62f, 0.84f, 0.96f, 1f),
                        bgTint = new Color(0.04f, 0.10f, 0.12f, 0.98f),
                        slides = new[]
                        {
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI I  •  PHỤC HỒI HÌNH HÀI",
                                headline = "Thuốc Giải Độc Hóa Lớn phát huy tác dụng",
                                bodyText = "Dòng dung dịch giải độc tổng hợp chảy qua cơ thể đúng lúc Lõi Kích Hoạt khởi động. Mạch máu dần ổn định, khung xương giãn nở đều đặn đưa bạn thoát khỏi thân phận tí hon.",
                                sceneNote = "Trạng thái cơ thể: Đã uống Thuốc Giải Độc Hóa Lớn"
                            },
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI II  •  HỒ SƠ BỎ NGỎ",
                                headline = "Chưa đạt trọn vẹn điều kiện True Ending",
                                bodyText = "Giữa làn khói từ Phòng Lõi đang sụp đổ, bạn buộc phải kích hoạt dịch chuyển khẩn cấp trước khi kịp thu thập hoặc giải mã toàn bộ dữ liệu tối ưu. Các máy chủ trong phòng thí nghiệm đã tự xóa dấu vết phía sau.",
                                sceneNote = "Cần kiểm tra: USB Dữ Liệu hoặc ngưỡng Độc / Mạng / Thời gian <= 10 phút"
                            },
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI III  •  BÌNH MINH LẶNG LẼ",
                                headline = "Cuộc sống trở lại, câu hỏi vẫn còn đó",
                                bodyText = "Bạn sống sót bước ra khỏi khu phức hợp ngầm với cơ thể khỏe mạnh. Dù vụ việc chưa thể phanh phui tận gốc ngay lập tức, bạn vẫn còn thời gian và sinh mạng để tiếp tục truy tìm chân tướng.",
                                sceneNote = "Kết cục: Sống sót & Hóa lớn thành công"
                            }
                        }
                    };

                case 3:
                    return new EndingPresentationData
                    {
                        endingNumber = 3,
                        endingId = "ENDING_3_DATA_SACRIFICE",
                        badgeText = "ENDING 3 / 4  •  DATA SACRIFICE",
                        title = "HY SINH VÌ DỮ LIỆU (DATA SACRIFICE)",
                        subtitle = "Mang được bí mật ra ánh sáng nhưng cơ thể chưa giải trừ độc tố",
                        epilogueQuote = "\"Sự thật nằm gọn trong lòng bàn tay, dù cái giá phải trả là chính hình hài và mạch độc chưa tan.\"",
                        primaryAccent = new Color(0.78f, 0.44f, 0.98f, 1f),
                        secondaryAccent = new Color(0.98f, 0.72f, 0.28f, 1f),
                        bgTint = new Color(0.08f, 0.05f, 0.14f, 0.98f),
                        slides = new[]
                        {
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI I  •  ƯU TIÊN DỮ LIỆU",
                                headline = "Giữ chặt chiếc USB Tối Mật giữa buồng phóng đại",
                                bodyText = "Sau khi hạ gục Thủ Lĩnh Đột Biến, bạn lao thẳng tới nhặt lấy USB Dữ Liệu Nghiên Cứu. Trong khoảnh khắc hệ thống đếm ngược phong tỏa, bạn chọn bảo vệ bằng chứng thay vì quay lại bào chế Thuốc Giải Độc Hóa Lớn.",
                                sceneNote = "Bằng chứng thu giữ: USB Dữ Liệu Nghiên Cứu (1/1)"
                            },
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI II  •  DI CHỨNG CHƯA DỨT",
                                headline = "Tia lượng tử chỉ có thể phóng đại tạm thời",
                                bodyText = "Không có Thuốc Giải Độc Hóa Lớn làm chất xúc tác ổn định, tia năng lượng từ Máy Phục Hồi chỉ tạm giải phóng bạn khỏi khu vực lõi. Tàn dư độc tố nano vẫn âm ỉ tồn tại trong cơ thể.",
                                sceneNote = "Cảnh báo sinh học: Chưa dùng Thuốc Giải Độc Hóa Lớn"
                            },
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI III  •  NIỀM HY VỌNG MONG MANH",
                                headline = "Đánh đổi bản thân để cứu những nạn nhân tương lai",
                                bodyText = "Toàn bộ tài liệu từ USB được gửi đi công khai, buộc dự án phi nhân tính phải đình chỉ. Còn bạn bước vào hành trình mới: chạy đua với thời gian để tìm công thức giải độc hoàn chỉnh.",
                                sceneNote = "Kết cục: Bảo toàn Dữ Liệu • Di chứng thu nhỏ vẫn còn"
                            }
                        }
                    };

                case 4:
                    return new EndingPresentationData
                    {
                        endingNumber = 4,
                        endingId = "ENDING_4_INCOMPLETE_ESCAPE",
                        badgeText = "ENDING 4 / 4  •  INCOMPLETE ESCAPE",
                        title = "THOÁT THÂN VỘI VÃ (INCOMPLETE ESCAPE)",
                        subtitle = "Thoát khỏi Phòng Lõi nhưng thiếu cả dữ liệu lẫn thuốc giải độc",
                        epilogueQuote = "\"Cánh cửa thép đã khép lại sau lưng, nhưng cả thuốc giải lẫn bí mật đều bị chôn vùi dưới lòng đất.\"",
                        primaryAccent = new Color(0.96f, 0.42f, 0.30f, 1f),
                        secondaryAccent = new Color(0.72f, 0.78f, 0.86f, 1f),
                        bgTint = new Color(0.11f, 0.05f, 0.06f, 0.98f),
                        slides = new[]
                        {
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI I  •  BÁO ĐỘNG KHẨN CẤP",
                                headline = "Kích hoạt Máy Trung Tâm trong tình trạng thiếu hụt",
                                bodyText = "Tiếng còi báo động đỏ vang khắp Phòng Lõi Trung Tâm. Bạn kích hoạt thành công mật mã khởi động của máy phục hồi, nhưng trên người không có USB Dữ Liệu cũng chưa từng uống Thuốc Giải Độc Hóa Lớn.",
                                sceneNote = "USB: 0/1  •  Thuốc Giải Độc Hóa Lớn: Chưa sử dụng"
                            },
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI II  •  TRỐN CHẠY GIỮA ĐỔ NÁT",
                                headline = "Lối thoát mở ra giữa làn khói đặc",
                                bodyText = "Các vách ngăn thép sập xuống khóa kín phòng thí nghiệm vĩnh viễn. Bạn kịp lách qua hành lang thoát hiểm trước khi hệ thống tự hủy kích hoạt, bỏ lại toàn bộ mẫu vật và hồ sơ mật phía sau.",
                                sceneNote = "Không thể quay lại thu thập công thức hay tài liệu"
                            },
                            new EndingSlidePage
                            {
                                chapterTag = "HỒI III  •  CHƯA PHẢI HỒI KẾT",
                                headline = "Thoát chết trong gang tấc nhưng vẫn mắc kẹt trong bóng tối",
                                bodyText = "Bạn sống sót rời khỏi Black Core, nhưng thiếu bằng chứng tố cáo và vẫn mang nguy cơ tái phát độc tố thu nhỏ. Hãy thử lại hành trình để tìm đủ Thuốc Giải Độc Hóa Lớn và USB Dữ Liệu!",
                                sceneNote = "Gợi ý: Chế tạo Thuốc Giải Độc Hóa Lớn & nhặt USB sau Boss Map 7 để mở True Ending"
                            }
                        }
                    };

                default:
                    return new EndingPresentationData
                    {
                        endingNumber = 0,
                        endingId = "GAME_OVER_POISON",
                        badgeText = "THẤT BẠI  •  NHIỄM ĐỘC 100%",
                        title = "NHIỄM ĐỘC TOÀN THÂN (GAME OVER)",
                        subtitle = "Thanh độc tố chạm ngưỡng 100% — Hết toàn bộ 3 mạng hồi sinh",
                        epilogueQuote = "\"Độc tố nano đã chiếm hoàn toàn cơ thể trước khi bạn kịp chạm tới Máy Phục Hồi.\"",
                        primaryAccent = new Color(0.94f, 0.22f, 0.42f, 1f),
                        secondaryAccent = new Color(0.68f, 0.30f, 0.92f, 1f),
                        bgTint = new Color(0.09f, 0.03f, 0.08f, 0.98f),
                        slides = new[]
                        {
                            new EndingSlidePage
                            {
                                chapterTag = "KẾT THÚC THẤT BẠI",
                                headline = "Cơ thể gục ngã do nhiễm độc 100%",
                                bodyText = "Sau 3 lần gục ngã (+25% độc mỗi lần), thanh độc đã chạm ngưỡng 100%. Lượt chơi kết thúc tại đây.",
                                sceneNote = "Gợi ý: Dùng Huyết Thanh Giải Độc [V] hoặc chế tạo Thuốc Giải Độc Hóa Lớn để bảo toàn mạng sống."
                            }
                        }
                    };
            }
        }
    }
}
