# 六级离线词表与点读器

这套 Windows 学习资料包含 1,263 个六级星标词条，提供英式音标、离线发音、中文释义和双语例句。

## 开始使用

在 GitHub 仓库首页选择 **Code → Download ZIP**，解压到可写的文件夹。双击 `六级离线点读器.exe`。程序从同目录的 `大学英语六级英汉词汇表（离线点读版）.pdf` 读取发音，移动时请将两个文件一起移动。

- 在词表中连续滚动，点击单词或音标即可听英音。
- 打开「两天背词」，默认浏览全部词条，也可以选择第 1 天或第 2 天。点左侧单词即可听发音，在右侧查看英式音标、中文释义和双语例句。
- 点「已背熟，移出」会把当前词移入「已背熟」列表，在该列表可将它放回待背。程序将个人进度写入本机程序目录的 `六级背词进度.txt`。换电脑时，可自行复制这个文件接续学习。

## 文件

| 位置 | 内容 |
| --- | --- |
| 根目录 | Windows x64 点读器及配套离线 PDF |
| materials/ | 两天自测题和答案、视频与词表重合清单、较早的星标例句点读版 PDF |
| src/ | C# 源码、内嵌词卡和发音索引 |

在 Windows x64 上可运行 `build.ps1` 从源码编译。脚本使用系统的 .NET Framework 编译器及 Windows 元数据，在 `build/` 生成点读器并复制配套 PDF。

## 资料来源

星标范围参照中国教育考试网的《全国大学英语四、六级考试大纲（2016 年修订版）》。[官方大纲](https://cet.neea.edu.cn/res/Home/1704/55b02330ac17274664f06d9d3db8249d.pdf)

基础释义和音标参考 exam-data/CETVocabulary。词表在此基础上筛选星标词条，补充释义、原创例句和译文，并加入离线音频。改编词表沿用 CC BY-NC-SA 4.0。[词汇数据来源](https://github.com/exam-data/CETVocabulary) · [许可条款](https://creativecommons.org/licenses/by-nc-sa/4.0/)

离线英音由 Piper 的 en_GB-cori-medium 语音合成。重合清单对照 B 站的《双刷英语六级核心1525单词（绿色护眼版）》制作。[语音模型](https://huggingface.co/rhasspy/piper-voices/tree/main/en/en_GB/cori/medium) · [对照视频](https://www.bilibili.com/video/BV1ib4y1L7Fb/)
