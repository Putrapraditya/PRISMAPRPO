function initPinModalHandlers() {
    const modal = document.getElementById('approvalPinModal');
    if (!modal) return;
    const form = modal.querySelector('#pinForm');
    const boxes = Array.from(modal.querySelectorAll('.pin-box'));
    const hiddenPin = form.querySelector('input[name="PIN"]');

    requestAnimationFrame(() => boxes[0]?.focus());
    boxes.forEach((box, i) => {
        box.addEventListener('input', e => {
            e.target.value = e.target.value.replace(/\D/g, '').slice(0, 1);
            if (e.target.value && i < boxes.length - 1) boxes[i + 1].focus();
        });
        box.addEventListener('keydown', e => {
            if (e.key === 'Backspace' && !box.value && i > 0) boxes[i - 1].focus();
        });
    });
    modal.addEventListener('paste', e => {
        const s = (e.clipboardData || window.clipboardData).getData('text').replace(/\D/g, '').slice(0, boxes.length);
        if (s) {
            boxes.forEach((b, i) => b.value = s[i] || '');
            boxes[Math.min(s.length, boxes.length) - 1]?.focus();
            e.preventDefault();
        }
    });

    form.addEventListener('submit', async (e) => {
        e.preventDefault();
        hiddenPin.value = boxes.map(b => b.value).join('');
        if (hiddenPin.value.length !== boxes.length) {
            window.showToast?.('PIN belum lengkap.', 'error');
            boxes[0].focus();
            return;
        }

        const resp = await fetch(form.action, {
            method: 'POST',
            body: new URLSearchParams(new FormData(form))
        });
        const ct = (resp.headers.get('content-type') || '').toLowerCase();
        if (ct.includes('text/html')) {
            const html = await resp.text();
            modal.outerHTML = html;
            wireKeteranganForm(form.action);
        } else {
            const res = await resp.json();
            if (res.success) {
                document.querySelectorAll('.app-modal').forEach(x => x.remove());
                window.showToast?.(res.message, 'success');
                setTimeout(() => window.location.assign(res.redirectUrl), 800);
            } else {
                window.showToast?.(res.message || 'Terjadi kesalahan.', 'error');
                boxes.forEach(b => b.value = '');
                boxes[0].focus();
            }
        }
    });
}

function wireKeteranganForm(postUrl) {
    const modal = document.getElementById('approvalReasonModal');
    if (!modal) return;
    const form = modal.querySelector('#keteranganForm');
    form.action = postUrl;
    form.addEventListener('submit', async (e) => {
        e.preventDefault();
        const res = await (await fetch(postUrl, {
            method: 'POST',
            body: new URLSearchParams(new FormData(form))
        })).json();
        if (res.success) {
            document.querySelectorAll('.app-modal').forEach(x => x.remove());
            window.showToast?.(res.message, 'success');
            setTimeout(() => window.location.assign(res.redirectUrl), 800);
        } else {
            window.showToast?.(res.message || 'Gagal menyimpan keterangan.', 'error');
        }
    });
}
