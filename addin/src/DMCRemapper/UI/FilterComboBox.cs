using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace DMCRemapper.UI
{
    /// <summary>
    /// Editable ComboBox that filters its items while you type (every typed word
    /// must appear in the item text, in any order, case-insensitive).
    /// ItemsSource must be an ICollectionView owned by this row (each row gets
    /// its own view, so filtering one row does not affect the others).
    /// Enter picks the first match; Esc or leaving the box restores the previous
    /// choice if nothing new was picked.
    /// </summary>
    public class FilterComboBox : ComboBox
    {
        TextBox _editor;
        bool _busy;

        public FilterComboBox()
        {
            IsEditable = true;
            IsTextSearchEnabled = false;
            StaysOpenOnEdit = true;
            MinWidth = 220;
        }

        ICollectionView View => ItemsSource as ICollectionView;

        // ---- Hover: tells the window which item the mouse is on (family preview) ----------

        /// <summary>Raised (bubbling) when the mouse moves onto an item of the open list, and with a
        /// null item when the list closes. See <see cref="ItemHoveredEventArgs"/>.</summary>
        public static readonly RoutedEvent ItemHoveredEvent = EventManager.RegisterRoutedEvent(
            "ItemHovered", RoutingStrategy.Bubble, typeof(EventHandler<ItemHoveredEventArgs>), typeof(FilterComboBox));

        public event EventHandler<ItemHoveredEventArgs> ItemHovered
        {
            add => AddHandler(ItemHoveredEvent, value);
            remove => RemoveHandler(ItemHoveredEvent, value);
        }

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);
            if (element is ComboBoxItem c)
            {
                c.MouseEnter -= OnItemMouseEnter;   // containers are reused: never twice
                c.MouseEnter += OnItemMouseEnter;
            }
        }

        void OnItemMouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is ComboBoxItem c && IsDropDownOpen)
                RaiseEvent(new ItemHoveredEventArgs(ItemHoveredEvent, this, ItemContainerGenerator.ItemFromContainer(c)));
        }

        /// <summary>Filter that always applies (the Family category filter), also while typing.
        /// Null: the row's <see cref="BlockRow.OptionFilter"/>, if this box is in a grid row.</summary>
        public Predicate<object> BaseFilter { get; set; }

        Predicate<object> Base => BaseFilter ?? (DataContext as BlockRow)?.OptionFilter;

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            if (_editor != null) _editor.TextChanged -= OnTextChanged;
            _editor = GetTemplateChild("PART_EditableTextBox") as TextBox;
            if (_editor != null) _editor.TextChanged += OnTextChanged;
        }

        void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_busy || View == null || !IsKeyboardFocusWithin) return;
            var text = _editor.Text ?? "";
            if (SelectedItem != null && SelectedItem.ToString() == text)
            {
                ClearFilter();
                return;
            }
            var terms = text.Split(new[] { ' ', ':' }, StringSplitOptions.RemoveEmptyEntries);
            _busy = true;
            try
            {
                int caret = _editor.CaretIndex;
                var baseFilter = Base;
                View.Filter = terms.Length == 0 ? baseFilter : (Predicate<object>)(o =>
                {
                    if (baseFilter != null && !baseFilter(o)) return false;
                    var s = o?.ToString() ?? "";
                    return terms.All(t => s.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
                });
                if (!IsDropDownOpen) IsDropDownOpen = true;
                // Filtering can reset the text box; put back what the user typed.
                if (_editor.Text != text) _editor.Text = text;
                _editor.CaretIndex = Math.Min(caret, text.Length);
                _editor.SelectionLength = 0;
            }
            finally
            {
                _busy = false;
            }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter && View != null)
            {
                var first = View.Cast<object>().FirstOrDefault();
                if (first != null && (SelectedItem == null || SelectedItem.ToString() != _editor?.Text))
                    SelectedItem = first;
                IsDropDownOpen = false;
                Restore();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape)
            {
                IsDropDownOpen = false;
                Restore();
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        protected override void OnDropDownClosed(EventArgs e)
        {
            base.OnDropDownClosed(e);
            Restore();
            RaiseEvent(new ItemHoveredEventArgs(ItemHoveredEvent, this, null));
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            if (!IsKeyboardFocusWithin) Restore();
        }

        void ClearFilter()
        {
            var baseFilter = Base;
            if (View != null && View.Filter != baseFilter) View.Filter = baseFilter;
        }

        /// <summary>Remove the filter and show the row's actual value again.</summary>
        void Restore()
        {
            _busy = true;
            try
            {
                ClearFilter();
                // A filter can push SelectedItem to null; the row model ignores null, so
                // re-read the bound value to resync the box with the row.
                GetBindingExpression(Selector.SelectedItemProperty)?.UpdateTarget();
                if (_editor != null && SelectedItem != null) _editor.Text = SelectedItem.ToString();
            }
            finally
            {
                _busy = false;
            }
        }
    }

    /// <summary>The item under the mouse in an open <see cref="FilterComboBox"/> (null: the list closed).</summary>
    public class ItemHoveredEventArgs : RoutedEventArgs
    {
        public object Item { get; }
        public FilterComboBox Box { get; }

        public ItemHoveredEventArgs(RoutedEvent e, FilterComboBox box, object item) : base(e, box)
        {
            Box = box;
            Item = item;
        }
    }
}
