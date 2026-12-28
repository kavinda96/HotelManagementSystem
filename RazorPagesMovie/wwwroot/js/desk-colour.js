(() => {
  const root = document.documentElement;
  const original = '#6736b0';
  function apply(hex) {
    if (!/^#[0-9a-f]{6}$/i.test(hex || '') || hex.toLowerCase() === original) {
      root.removeAttribute('data-tinted');
      root.style.removeProperty('--hotel-source');
      return;
    }
    const rgb = hex.slice(1).match(/../g).map(pair => parseInt(pair, 16));
    // Keep white button text legible even for pastel selections.
    function luminance(channels) {
      return channels.reduce((sum, n, i) => {
        const v = n / 255;
        return sum + [0.2126, 0.7152, 0.0722][i] *
          (v <= .04045 ? v / 12.92 : ((v + .055) / 1.055) ** 2.4);
      }, 0);
    }
    let fill = rgb;
    while (luminance(fill) > .14) fill = fill.map(v => Math.floor(v * .96));
    root.style.setProperty('--hotel-source', 'rgb(' + fill.join(',') + ')');
    root.setAttribute('data-tinted', '');
  }
  apply(root.dataset.deskColour);
  document.addEventListener('DOMContentLoaded', () => {
    const form = document.querySelector('#desk-colour form');
    if (!form) return;
    const field = form.querySelector('input[type=color]');
    const buttons = form.querySelectorAll('[data-colour]');
    function preview() {
      apply(field.value);
      form.querySelector('output').value = field.value.toUpperCase();
      buttons.forEach(b => b.setAttribute('aria-pressed', String(b.dataset.colour === field.value)));
    }
    buttons.forEach(b => b.addEventListener('click', () => {
      field.value = b.dataset.colour;
      preview();
    }));
    form.querySelector('.desk-swatches').hidden = false;
    field.addEventListener('input', preview);
    form.addEventListener('reset', () => setTimeout(preview, 0));
    preview();
  });
})();
