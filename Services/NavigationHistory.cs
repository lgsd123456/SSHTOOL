using System.Collections.Generic;

namespace KiroSSH.Services
{
    // Browser-style back/forward history for a file pane.
    public class NavigationHistory
    {
        private readonly List<string> _items = new List<string>();
        private readonly int _capacity;
        private int _index = -1;

        public NavigationHistory(int capacity = 100)
        {
            _capacity = capacity < 2 ? 2 : capacity;
        }

        public string Current => _index >= 0 ? _items[_index] : null;
        public bool CanGoBack => _index > 0;
        public bool CanGoForward => _index >= 0 && _index < _items.Count - 1;
        public int Count => _items.Count;

        public void Visit(string path)
        {
            if (string.IsNullOrEmpty(path) || path == Current) return;
            if (_index < _items.Count - 1) _items.RemoveRange(_index + 1, _items.Count - _index - 1);
            _items.Add(path);
            if (_items.Count > _capacity) _items.RemoveAt(0);
            _index = _items.Count - 1;
        }

        public string PeekBack() => CanGoBack ? _items[_index - 1] : null;
        public string PeekForward() => CanGoForward ? _items[_index + 1] : null;

        public string GoBack()
        {
            if (!CanGoBack) return null;
            _index--;
            return Current;
        }

        public string GoForward()
        {
            if (!CanGoForward) return null;
            _index++;
            return Current;
        }
    }
}
