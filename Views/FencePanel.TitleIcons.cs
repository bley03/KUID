using KUID.Services;

namespace KUID.Views
{
    public partial class FencePanel
    {
        private static string CurrentTitleIconStyle =>
            TitleIconSets.Norm(FenceManager.Instance.Settings.TitleIconStyle);

        /// <summary>Redibuja los iconos de la barra de título con el estilo elegido en Configuración → Aspecto.</summary>
        public void ApplyTitleIconStyle()
        {
            string st = CurrentTitleIconStyle;
            FolderIcon.Content   = TitleIconSets.Build(TitleIconRole.Folder,   st);
            LockIcon.Content     = TitleIconSets.Build(TitleIconRole.Lock,     st, _isLocked);
            PinIcon.Content      = TitleIconSets.Build(TitleIconRole.Pin,      st, _isPinned);
            CollapseIcon.Content = TitleIconSets.Build(TitleIconRole.Collapse, st, _isCollapsed);
            SettingsIcon.Content = TitleIconSets.Build(TitleIconRole.Settings, st);
            DeleteIcon.Content   = TitleIconSets.Build(TitleIconRole.Delete,   st);
        }

        private void UpdatePinUI() =>
            PinIcon.Content = TitleIconSets.Build(TitleIconRole.Pin, CurrentTitleIconStyle, _isPinned);

        private void SetCollapseIcon(bool collapsed) =>
            CollapseIcon.Content = TitleIconSets.Build(TitleIconRole.Collapse, CurrentTitleIconStyle, collapsed);
    }
}
