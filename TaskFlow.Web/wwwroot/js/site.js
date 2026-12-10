document.querySelectorAll('[data-toggle-password]').forEach(function (button) {
    button.addEventListener('click', function () {
        const input = document.getElementById(button.dataset.togglePassword);
        const showing = input.type === 'text';
        input.type = showing ? 'password' : 'text';
        const label = button.querySelector('[data-password-toggle-label]') ?? button;
        label.textContent = showing ? 'Show' : 'Hide';
        const icon = button.querySelector('.bi');
        icon?.classList.toggle('bi-eye', showing);
        icon?.classList.toggle('bi-eye-slash', !showing);
    });
});

const passwordRules = document.querySelectorAll('[data-password-rule]');
if (passwordRules.length > 0) {
    const password = document.getElementById('Password');
    const status = document.getElementById('password-rule-status');
    const confirmation = document.getElementById('ConfirmPassword');
    const copyPassword = document.getElementById('copy-registration-password');
    const isMet = {
        length: value => value.length >= 8,
        digit: value => /[0-9]/.test(value),
        lowercase: value => /[a-z]/.test(value),
        uppercase: value => /[A-Z]/.test(value)
    };

    function updatePasswordRules() {
        let metCount = 0;
        copyPassword.disabled = password.value.length === 0;
        for (const rule of passwordRules) {
            const met = isMet[rule.dataset.passwordRule](password.value);
            rule.classList.toggle('is-met', met);
            rule.firstElementChild.textContent = met ? '✓' : '•';
            if (met) metCount++;
        }

        const message = password.value ? metCount + ' of ' + passwordRules.length + ' password rules met.' : '';
        if (status.textContent !== message) status.textContent = message;
    }

    copyPassword.addEventListener('click', () => {
        confirmation.value = password.value;
        confirmation.dispatchEvent(new Event('input', { bubbles: true }));
        confirmation.dispatchEvent(new Event('change', { bubbles: true }));
        confirmation.focus();
    });

    password.addEventListener('input', updatePasswordRules);
    password.addEventListener('change', updatePasswordRules);
    password.form.addEventListener('reset', () => requestAnimationFrame(updatePasswordRules));
    window.addEventListener('pageshow', updatePasswordRules);
    updatePasswordRules();
}

const navigation = document.getElementById('navigation');
if (navigation) {
    const toggle = document.querySelector('[aria-controls="navigation"]');
    document.addEventListener('keydown', event => {
        if (event.key === 'Escape' && navigation.classList.contains('show')) {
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
