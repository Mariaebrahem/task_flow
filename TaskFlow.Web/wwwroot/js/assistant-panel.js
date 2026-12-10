(() => {
    const launcher = document.getElementById('assistant-launcher');
    const panel = document.getElementById('assistant-panel');
    if (!launcher || !panel) return;
    const frame = panel.querySelector('.assistant-frame');
    const expand = panel.querySelector('.assistant-expand');

    function setOpen(open) {
        panel.hidden = !open;
        launcher.setAttribute('aria-expanded', String(open));
        const label = open ? 'Close Flow Assistant' : 'Open Flow Assistant';
        launcher.setAttribute('aria-label', label);
        launcher.title = label;
        if (open) {
            if (!frame.hasAttribute('src')) frame.src = frame.dataset.src;
            panel.querySelector('[data-assistant-close]').focus();
        } else {
            launcher.focus();
        }
    }

    launcher.addEventListener('click', () => setOpen(panel.hidden));
    panel.querySelectorAll('[data-assistant-close]').forEach(button => {
        button.addEventListener('click', () => setOpen(false));
    });

    function closeOnEscape(event) {
        if (event.key !== 'Escape' || event.defaultPrevented || panel.hidden) return;
        event.preventDefault();
        setOpen(false);
    }
    panel.addEventListener('keydown', closeOnEscape);
    launcher.addEventListener('keydown', closeOnEscape);

    expand.addEventListener('click', () => {
        const url = new URL(expand.href);
        const sessionId = new URLSearchParams(frame.contentWindow?.location.search).get('sessionId');
        if (sessionId) url.searchParams.set('sessionId', sessionId);
        else url.searchParams.delete('sessionId');
        expand.href = url.href;
    });

    frame.addEventListener('load', () => {
        frame.contentDocument?.addEventListener('keydown', closeOnEscape);
    });
})();