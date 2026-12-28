(() => {
    const labels = JSON.parse(document.getElementById('keeper-si')?.textContent || '{}');
    const ui = key => Object.prototype.hasOwnProperty.call(labels, key) ? labels[key] : key;
    const form = document.getElementById('account');
    const password = form.querySelector('.password input');
    const reveal = document.getElementById('reveal');
    const caps = document.getElementById('caps');
    const submit = document.getElementById('login-submit');
    reveal.hidden = false;
    reveal.onclick = () => {
        const visible = password.type === 'password';
        password.type = visible ? 'text' : 'password';
        reveal.setAttribute('aria-pressed', String(visible));
    };
    password.onkeydown = password.onkeyup = e => caps.hidden = !e.getModifierState('CapsLock');
    password.onblur = () => caps.hidden = true;
    form.addEventListener('submit', e => {
        if (submit.disabled) e.preventDefault();
        if (e.defaultPrevented) return;
        submit.disabled = true;
        submit.textContent = ui('Signing in…');
    });
    window.addEventListener('pageshow', () => {
        submit.disabled = false;
        submit.textContent = ui('Sign in');
        password.type = 'password';
        reveal.setAttribute('aria-pressed', 'false');
    });
})();
