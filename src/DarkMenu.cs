// Netbeast - the look of right-click menus
using System.Drawing;
using System.Windows.Forms;

class DarkMenu : ToolStripProfessionalRenderer
{
    public DarkMenu()
        : base(new DarkColors()) { }

    protected override void Initialize(ToolStrip t)
    {
        base.Initialize(t);
        Lang.Hook(t);
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        Lang.Now(e.ToolStrip);
        base.OnRenderToolStripBackground(e);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = Color.White;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Color.Gainsboro;
        base.OnRenderArrow(e);
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground
        {
            get { return Theme.Panel; }
        }
        public override Color MenuBorder
        {
            get { return Theme.Line; }
        }
        public override Color MenuItemBorder
        {
            get { return Theme.Accent; }
        }
        public override Color MenuItemSelected
        {
            get { return Theme.PanelHi; }
        }
        public override Color MenuItemSelectedGradientBegin
        {
            get { return Theme.PanelHi; }
        }
        public override Color MenuItemSelectedGradientEnd
        {
            get { return Theme.PanelHi; }
        }
        public override Color ImageMarginGradientBegin
        {
            get { return Theme.Panel; }
        }
        public override Color ImageMarginGradientMiddle
        {
            get { return Theme.Panel; }
        }
        public override Color ImageMarginGradientEnd
        {
            get { return Theme.Panel; }
        }
        public override Color SeparatorDark
        {
            get { return Theme.Line; }
        }
    }
}
