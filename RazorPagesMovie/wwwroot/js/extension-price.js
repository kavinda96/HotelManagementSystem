(() => {
    const mode = document.querySelector('.departure-form [name="PriceMode"]');
    const amount = document.getElementById('extensionAmount');
    const total = amount.querySelector('input');
    function update() {
        const agreed = mode.value === 'Agreed';
        amount.hidden = total.disabled = !agreed;
        total.required = agreed;
    }
    mode.addEventListener('change', update);
    window.addEventListener('pageshow', update);
    update();
})();
