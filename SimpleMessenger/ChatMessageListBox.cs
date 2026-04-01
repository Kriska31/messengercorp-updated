using System.Windows.Forms;

namespace SimpleMessenger
{
    /// <summary>
    /// ListBox с доступным пересчётом высот строк (OwnerDrawVariable).
    /// </summary>
    internal sealed class ChatMessageListBox : ListBox
    {
        public void RefreshItemHeights()
        {
            RefreshItems();
        }
    }
}
