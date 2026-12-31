// Character pairs limited to the bundled Simplified Chinese UI vocabulary.
namespace ModConfigEnhance
{
    internal static class LinkageTraditional
    {
        private const string Simplified = "与两个为举么义于仅从们优会体余侧关内册写冲决况准减几凭则刚创删别务动区协单占卫却厅历压参双发变叠台号后启响围图圆场坏块处备复头实宽对导将尝层属带帧并广应开异弃张弹强归当录态总恒戏户扰抛护报拟拨择挂损换数断无旧时昵显暂机杂条来标样检榄没浅测浓渐游灵点状独环现画皱着码础确离种称签简类纠约级纯线组细终经绑结给络绝统继绪续缓编缘缩网联肤节范营蓝虚衔补装见观规视觉触计认让议记许设证诊词译试话该详语误请读调负败质贴资转轮载输边达迁过还这进远连迟选里钟钩错键长闭问间队阴际随隐静页顶项顺须预频题颜额驻验骤鲜齐";
        private const string Traditional = "與兩個為舉麼義於僅從們優會體餘側關內冊寫衝決況準減幾憑則剛創刪別務動區協單佔衛卻廳歷壓參雙發變疊臺號後啟響圍圖圓場壞塊處備復頭實寬對導將嘗層屬帶幀並廣應開異棄張彈強歸當錄態總恆戲戶擾拋護報擬撥擇掛損換數斷無舊時暱顯暫機雜條來標樣檢欖沒淺測濃漸遊靈點狀獨環現畫皺著碼礎確離種稱籤簡類糾約級純線組細終經綁結給絡絕統繼緒續緩編緣縮網聯膚節範營藍虛銜補裝見觀規視覺觸計認讓議記許設證診詞譯試話該詳語誤請讀調負敗質貼資轉輪載輸邊達遷過還這進遠連遲選裡鍾鉤錯鍵長閉問間隊陰際隨隱靜頁頂項順須預頻題顏額駐驗驟鮮齊";
        internal static string Convert(string source)
        {
            var letters = source.Replace("设置","設定").Replace("配置","設定").Replace("默认","預設")
                .Replace("软件","軟體").Replace("屏幕","螢幕").Replace("文件","檔案")
                .Replace("调试","偵錯").Replace("菜单","選單").Replace("后台","背景").Replace("界面","介面")
                .Replace("加载","載入").Replace("信息","資訊").Replace("日志","記錄").Replace("服务器","伺服器")
                .Replace("回复","回覆").Replace("重复","重複").Replace("头发","頭髮").Replace("后端","後端")
                .Replace("快捷键","快速鍵").Replace("鼠标","滑鼠").Replace("里面","裡面").ToCharArray();
            for (int i = 0; i < letters.Length; i++)
            {
                int index = Simplified.IndexOf(letters[i]);
                if (index >= 0) letters[i] = Traditional[index];
            }
            return new string(letters);
        }
    }
}
