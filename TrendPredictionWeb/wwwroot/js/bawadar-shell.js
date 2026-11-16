// Bawadar shell: side menu + theme toggle (UI only, no backend)
(function () {
    var d = document, root = d.documentElement;
    var burger = d.getElementById('bwBurger');
    var drawer = d.getElementById('bwDrawer');
    var scrim = d.getElementById('bwScrim');
    var closeBtn = d.getElementById('bwClose');
    var themeBtn = d.getElementById('bwTheme');

    function setOpen(open) {
        root.classList.toggle('bw-drawer-open', open);
        if (burger) burger.setAttribute('aria-expanded', open ? 'true' : 'false');
        if (drawer) drawer.setAttribute('aria-hidden', open ? 'false' : 'true');
    }
    if (burger) burger.addEventListener('click', function () { setOpen(!root.classList.contains('bw-drawer-open')); });
    if (scrim) scrim.addEventListener('click', function () { setOpen(false); });
    if (closeBtn) closeBtn.addEventListener('click', function () { setOpen(false); });
    d.addEventListener('keydown', function (e) { if (e.key === 'Escape') setOpen(false); });

    if (themeBtn) themeBtn.addEventListener('click', function () {
        var next = root.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
        root.setAttribute('data-theme', next);
        root.setAttribute('data-bs-theme', next); // Bootstrap's own dark mode (cards, forms, tables, text)
        try { localStorage.setItem('bwTheme', next); } catch (e) { }
        // charts / pages can listen to this to re-color themselves
        d.dispatchEvent(new CustomEvent('bw-theme-changed', { detail: next }));
    });
    // ---- Chart.js: make axis/legend text readable in Dark mode (charts are created by each page) ----
    function themeCharts() {
        if (typeof Chart === 'undefined') return;
        var dark = root.getAttribute('data-theme') === 'dark';
        var text = dark ? '#cbd5e1' : '#666666';
        var grid = dark ? 'rgba(226,232,240,.14)' : 'rgba(0,0,0,.1)';
        try { Chart.defaults.color = text; Chart.defaults.borderColor = grid; } catch (e) { }
        var all = Chart.instances ? Object.keys(Chart.instances).map(function (k) { return Chart.instances[k]; }) : [];
        all.forEach(function (c) {
            try {
                var o = c.options || {};
                Object.keys(o.scales || {}).forEach(function (k) {
                    var sc = o.scales[k];
                    sc.ticks = sc.ticks || {}; sc.ticks.color = text;
                    if (sc.grid && sc.grid.display === false) { } else { sc.grid = sc.grid || {}; sc.grid.color = grid; }
                    if (sc.title) sc.title.color = text;
                });
                if (o.plugins && o.plugins.legend && o.plugins.legend.labels) o.plugins.legend.labels.color = text;
                else { o.plugins = o.plugins || {}; o.plugins.legend = o.plugins.legend || {}; o.plugins.legend.labels = { color: text }; }
                c.update('none');
            } catch (e) { }
        });
    }
    window.addEventListener('load', themeCharts);
    d.addEventListener('bw-theme-changed', themeCharts);
})();