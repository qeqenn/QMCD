using System.Drawing;
using System.Windows.Forms;

namespace QuickMinecraftDownloader
{
    public partial class Form1
    {
        private static readonly Color PageBack = Color.FromArgb(244, 246, 250);
        private static readonly Color TextColor = Color.FromArgb(31, 41, 55);
        private static readonly Color MutedTextColor = Color.FromArgb(71, 85, 105);
        private static readonly Color BorderColor = Color.FromArgb(203, 213, 225);
        private static readonly Color PrimaryColor = Color.FromArgb(37, 99, 235);
        private static readonly Color PrimaryHoverColor = Color.FromArgb(29, 78, 216);
        private static readonly Color PrimaryPressedColor = Color.FromArgb(30, 64, 175);
        private static readonly Color SecondaryHoverColor = Color.FromArgb(241, 245, 249);
        private static readonly Color SecondaryPressedColor = Color.FromArgb(226, 232, 240);

        /// <summary>统一的界面字体与配色，仅调整外观，不改变控件的布局与交互逻辑。</summary>
        private void ApplyTheme()
        {
            BackColor = PageBack;
            ForeColor = TextColor;

            // 导航与分组容器
            menuStrip1.BackColor = Color.White;
            menuStrip1.ForeColor = TextColor;
            menuStrip1.Renderer = new ToolStripProfessionalRenderer(new ThemeColorTable());
            GameVerPanel.BackColor = Color.Transparent;
            ModLoaderPanel.BackColor = Color.Transparent;

            foreach (Control control in new Control[] { label1, label2, label3 })
            {
                control.ForeColor = TextColor;
                control.Font = new Font(Font, FontStyle.Bold);
            }

            // 单选项跟随浅色背景
            foreach (RadioButton radio in new[] { 正式版, 预览版, 愚人节版, 远古版, 无加载器, Forge, NeoForge, Fabric, Optifine })
            {
                radio.BackColor = Color.Transparent;
                radio.ForeColor = TextColor;
                radio.Cursor = Cursors.Hand;
            }

            // 次要按钮：白底细边框
            StyleSecondaryButton(选择文件夹);
            StyleSecondaryButton(扫描文件夹);
            StyleSecondaryButton(刷新GameVer);

            // 主按钮：品牌蓝
            StylePrimaryButton(开始安装);

            // 日志区：白底卡片与更小的等宽感字体
            日志.BackColor = Color.White;
            日志.ForeColor = MutedTextColor;
            日志.BorderStyle = BorderStyle.FixedSingle;
            日志.Font = CreateUiFont(9.5F);
            堆肥桶.SizeMode = PictureBoxSizeMode.Zoom;
        }

        private static void StylePrimaryButton(Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = PrimaryHoverColor;
            button.FlatAppearance.MouseDownBackColor = PrimaryPressedColor;
            button.BackColor = PrimaryColor;
            button.ForeColor = Color.White;
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
            button.Font = new Font(button.Font, FontStyle.Bold);
        }

        private static void StyleSecondaryButton(Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = BorderColor;
            button.FlatAppearance.MouseOverBackColor = SecondaryHoverColor;
            button.FlatAppearance.MouseDownBackColor = SecondaryPressedColor;
            button.BackColor = Color.White;
            button.ForeColor = TextColor;
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
        }

        private static Font CreateUiFont(float size, FontStyle style = FontStyle.Regular)
        {
            HashSet<string> installed = FontFamily.Families
                .Select(family => family.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string name in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" })
            {
                if (installed.Contains(name))
                    return new Font(name, size, style);
            }
            return new Font(FontFamily.GenericSansSerif, size, style);
        }

        /// <summary>菜单栏配色：与页面一致的浅色主题。</summary>
        private sealed class ThemeColorTable : ProfessionalColorTable
        {
            public override Color MenuStripGradientBegin => Color.White;
            public override Color MenuStripGradientEnd => Color.White;
            public override Color ToolStripDropDownBackground => Color.White;
            public override Color MenuItemSelected => SecondaryHoverColor;
            public override Color MenuItemSelectedGradientBegin => SecondaryHoverColor;
            public override Color MenuItemSelectedGradientEnd => SecondaryHoverColor;
            public override Color MenuItemPressedGradientBegin => Color.White;
            public override Color MenuItemPressedGradientEnd => Color.White;
            public override Color MenuItemBorder => BorderColor;
            public override Color ImageMarginGradientBegin => Color.White;
            public override Color ImageMarginGradientMiddle => Color.White;
            public override Color ImageMarginGradientEnd => Color.White;
            public override Color SeparatorDark => BorderColor;
        }
    }
}
