(() => {
    const labels = JSON.parse(document.getElementById('keeper-si')?.textContent || '{}');
    const ui = key => labels[key] || key;
    document.querySelector(".summary-jump")?.addEventListener("click", () => {
        const summary = document.querySelector(".fo-layout > aside");
        summary?.focus({preventScroll:true});
        summary?.scrollIntoView({block:"start"});
    });
    const form = document.querySelector('#hotel-brand form');
    if (form) {
        const file = form.querySelector('[type=file]');
        const preview = form.querySelector('img');
        const value = form.elements.namedItem('value');
        const save = form.querySelector('[type=submit]');
        const notice = form.querySelector('[role=status]');
        let revision = 0;
        form.querySelector('[type=button]').onclick = () => {
            revision++;
            file.value = '';
            preview.hidden = true;
            value.value = 'remove';
            notice.textContent = '';
            save.disabled = false;
        };
        file.onchange = async () => {
            const image = file.files[0];
            if (!image) return;
            const id = ++revision;
            save.disabled = true;
            notice.textContent = ui('Loading…');
            let bitmap;
            try {
                if (image.size > 2097152 || !['image/jpeg','image/png','image/webp'].includes(image.type))
                    throw new Error();
                bitmap = await createImageBitmap(image);
                if (revision !== id) return;
                const canvas = document.createElement('canvas');
                canvas.width = canvas.height = 96;
                const ctx = canvas.getContext('2d');
                const scale = 96 / Math.max(bitmap.width,bitmap.height);
                const w = bitmap.width * scale, h = bitmap.height * scale;
                ctx.drawImage(bitmap,(96-w)/2,(96-h)/2,w,h);
                const bytes = ctx.getImageData(0,0,96,96).data;
                let binary = '';
                for (const b of bytes) binary += String.fromCharCode(b);
                value.value = btoa(binary);
                preview.src = canvas.toDataURL();
                preview.hidden = false;
                notice.textContent = '';
            } catch {
                if (revision !== id) return;
                file.value = '';
                notice.textContent = ui('Select a PNG, JPEG or WebP image up to 2 MB.');
            } finally {
                bitmap?.close();
                if (revision === id) save.disabled = false;
            }
        };
    }
    document.querySelectorAll('.copy-field').forEach(button => {
        button.onclick = async () => {
            try {
                await navigator.clipboard.writeText(button.previousElementSibling.textContent);
                button.textContent = ui('Copied');
            } catch { button.textContent = ui('Copy failed'); }
            setTimeout(() => button.textContent = ui('Copy'),1800);
        };
    });
})();
