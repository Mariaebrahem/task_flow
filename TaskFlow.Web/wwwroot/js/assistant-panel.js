(() => {
    const panel = document.getElementById('assistant-panel');
    const frame = panel.querySelector('.assistant-frame');
    const expand = panel.querySelector('.assistant-expand');

    panel.addEventListener('show.bs.offcanvas', () => {
        if (!frame.hasAttribute('src')) frame.src = frame.dataset.src;
    });

    expand.addEventListener('click', () => {
        const url = new URL(expand.href);
        const sessionId = new URLSearchParams(frame.contentWindow?.location.search).get('sessionId');
        if (sessionId) url.searchParams.set('sessionId', sessionId);
        else url.searchParams.delete('sessionId');
        expand.href = url.href;
    });

    frame.addEventListener('load', () => {
        frame.contentDocument?.addEventListener('keydown', event => {
            if (event.key !== 'Escape' || event.defaultPrevented) return;
            bootstrap.Offcanvas.getInstance(panel)?.hide();
        });
    });
})();
