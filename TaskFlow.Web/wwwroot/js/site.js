document.querySelectorAll('[data-toggle-password]').forEach(function (button) {
    button.addEventListener('click', function () {
        const input = document.getElementById(button.dataset.togglePassword);
        if (!input) return;
        const showing = input.type === 'text';
        input.type = showing ? 'password' : 'text';
        button.textContent = showing ? 'Show' : 'Hide';
        button.setAttribute('aria-pressed', String(!showing));
    });
});

const navigation = document.getElementById('navigation');
if (navigation) {
    const toggle = document.querySelector('[aria-controls="navigation"]');
    document.addEventListener('keydown', event => {
        if (event.key === 'Escape' && toggle && navigation.classList.contains('show')) {
            bootstrap.Collapse.getOrCreateInstance(navigation).hide();
            toggle.focus();
        }
    });
    for (const link of navigation.querySelectorAll('a')) {
        if (link.pathname === location.pathname && link.search === location.search && link.hash === location.hash) {
            link.setAttribute('aria-current', 'page');
        }
    }
    navigation.addEventListener('click', event => {
        if (event.target.closest('a') && navigation.classList.contains('show')) bootstrap.Collapse.getOrCreateInstance(navigation).hide();
    });
}
