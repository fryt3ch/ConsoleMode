using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ConsoleMode.Features.Display.Layout;
using ConsoleMode.Features.Display.Monitors;
using ConsoleMode.Localization;

namespace ConsoleMode.UI.Controls;

public sealed partial class DisplayLayoutEditor : UserControl
{
    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_suppressItemEvents || sender is not LayoutMonitorItem item)
        {
            return;
        }

        if (e.PropertyName == nameof(LayoutMonitorItem.Enabled))
        {
            if (item.Enabled)
            {
                LayoutGeometry.PlaceNewItem(item, _items);
                if (!_items.Any(candidate => candidate.Enabled && candidate.Primary))
                {
                    MakePrimaryInternal(item);
                }
            }
            else if (item.Primary)
            {
                item.Primary = false;
                var next = _items.FirstOrDefault(candidate => candidate.Enabled && !ReferenceEquals(candidate, item));

                if (next is not null)
                {
                    MakePrimaryInternal(next);
                }
            }

            _selected = item;
            RaiseChanged();
            RebuildCanvas();
            UpdateSelectionPanel();
        }
    }

    private void Chip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { DataContext: LayoutMonitorItem item })
        {
            SelectItem(item, rebuild: true);
        }
    }

    private void MonitorBorder_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border border || border.Tag is not LayoutMonitorItem item)
        {
            return;
        }

        SelectItem(item, rebuild: false);

        if (!item.Enabled || item.Primary)
        {
            e.Handled = true;
            return;
        }

        if (!e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _dragging = true;
        _dragItem = item;
        _dragBorder = border;
        _dragStart = e.GetPosition(LayoutCanvas);
        _dragStartX = item.X;
        _dragStartY = item.Y;
        _dragScale = _scale;
        _dragOriginX = _originX;
        _dragOriginY = _originY;
        _dragPad = _renderPad;

        e.Pointer.Capture(border);
        e.Handled = true;
    }

    private void MonitorBorder_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || _dragItem is null || _dragBorder is null)
        {
            return;
        }

        var point = e.GetPosition(LayoutCanvas);
        var dx = (point.X - _dragStart.X) / Math.Max(0.0001, _dragScale);
        var dy = (point.Y - _dragStart.Y) / Math.Max(0.0001, _dragScale);

        var rawX = _dragStartX + (int)Math.Round(dx);
        var rawY = _dragStartY + (int)Math.Round(dy);

        var (x, y) = LayoutGeometry.ResolveDragPosition(_dragItem, rawX, rawY, _dragScale, _items);

        _dragItem.X = x;
        _dragItem.Y = y;

        Canvas.SetLeft(_dragBorder, _dragPad + (x - _dragOriginX) * _dragScale);
        Canvas.SetTop(_dragBorder, _dragPad + (y - _dragOriginY) * _dragScale);
        e.Handled = true;
    }

    private void MonitorBorder_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        CompleteDrag(e.Pointer);
    }

    private void MonitorBorder_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        CompleteDrag(null);
    }

    private void CompleteDrag(IPointer? pointer)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        pointer?.Capture(null);
        _dragItem = null;
        _dragBorder = null;

        RaiseChanged();
        RebuildCanvas();
        UpdateSelectionPanel();
    }

}
