// uploadManager.js
export class UploadManager {
    constructor(
        fileListDiv,
        messageDiv,
        progressBarDiv,
        maxFileCount,
        uploadUrl,
        syncFileUrl,
        cekSessionIdUrl,
        baseUrlImage,
        sessionId,
        deleteUrl,                 // <-- pakai Url.Action dari view
        existingFiles = []
    ) {
        this.fileListDiv = fileListDiv;
        this.messageDiv = messageDiv;
        this.progressBarDiv = progressBarDiv;
        this.maxFileCount = maxFileCount;
        this.uploadUrl = uploadUrl;
        this.syncFileRul = syncFileUrl;
        this.ceksessionid = cekSessionIdUrl;
        this.baseurlimage = (baseUrlImage || '').replace(/\/+$/, '');
        this.sessionId = sessionId;
        this.deleteUrl = deleteUrl;

        this.reset(existingFiles);
    }

    // -------------------- public --------------------
    addFiles(files) {
        const remain = this.maxFileCount - this.allFiles.length;
        const toAdd = [...files].slice(0, remain);
        if (!toAdd.length) { this._showMsg(`Maksimal ${this.maxFileCount} file.`, 'red'); return; }

        this.newFiles.push(...toAdd);
        this.allFiles.push(...toAdd);
        this._render();
    }

    reset(existingFiles = []) {
        this.existingFiles = [...existingFiles]; // { id, originalName, storedName, size, uploadPath, mimeType }
        this.allFiles = [...existingFiles];
        this.newFiles = [];                       // File object yang baru
        this._render();
        this._hideProgress();
    }

    async remove(index) {
        const file = this.allFiles[index];
        if (!file) return;

        if (file.id) {
            // File lama -> hapus langsung di server
            try {
                const url = `${this.deleteUrl}?fileId=${encodeURIComponent(file.id)}`;
                const res = await fetch(url, { method: 'DELETE' });
                const json = await res.json().catch(() => ({}));
                if (!res.ok || json.success === false) {
                    this._showMsg(json.message || 'Gagal menghapus file di server.', 'red');
                    return;
                }
                this.existingFiles = this.existingFiles.filter(f => f.id !== file.id);
            } catch {
                this._showMsg('Gagal terhubung ke server saat hapus file.', 'red');
                return;
            }
        } else {
            // File baru (belum diupload)
            this.newFiles = this.newFiles.filter(f => f !== file);
        }

        this.allFiles.splice(index, 1);
        this._render();
        this._updateMsg();
        this._showMsg('File dihapus.', 'green');
    }

    async edit() {
        // 1) Sinkron file lama yang dipertahankan
        const keepIds = this.allFiles.filter(f => f.id).map(f => f.id);

        try {
            const syncRes = await fetch(this.syncFileRul, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ sessionId: this.sessionId, keepIds })
            });
            if (!syncRes.ok) {
                this._showMsg('Gagal sinkronisasi file lama.', 'red');
                return;
            }
        } catch {
            this._showMsg('Gagal terhubung ke server saat sinkronisasi.', 'red');
            return;
        }

        // 2) Kalau tidak ada file baru
        if (!this.newFiles.length) {
            this._showMsg('Perubahan disimpan.', 'green');
            await this.loadExisting(); // refresh state dari DB
            return;
        }

        // 3) Upload file baru 1-per-1 dengan progress
        this._showProgress(this.newFiles.length);
        for (let i = 0; i < this.newFiles.length; i++) {
            try {
                await this._uploadSingle(this.newFiles[i], i);
            } catch {
                // tandai baris ini selesai agar total progress jalan terus
                this._updateProgress(i, 100);
                this._showMsg('Sebagian upload gagal. Coba lagi untuk file yang gagal.', 'red');
            }
        }

        this._hideProgress();
        this._showMsg('Semua file berhasil diupload.', 'green');
        await this.loadExisting(); // muat ulang dari DB
    }

    async loadExisting() {
        try {
            const res = await fetch(`${this.ceksessionid}?sessionId=${encodeURIComponent(this.sessionId)}`);
            const data = await res.json();
            this.reset(data.files || []);
        } catch {
            this._showMsg('Gagal memuat daftar file.', 'red');
        }
    }

    // -------------------- "private" (konvensi underscore) --------------------
    async _uploadSingle(file, idx) {
        const form = new FormData();
        form.append('files', file);
        form.append('sessionId', this.sessionId);

        const xhr = new XMLHttpRequest();
        xhr.open('POST', this.uploadUrl);

        xhr.upload.onprogress = (e) => {
            if (e.lengthComputable) {
                const percent = Math.round((e.loaded / e.total) * 100);
                this._updateProgress(idx, percent);
            }
        };

        return new Promise((resolve, reject) => {
            xhr.onload = () => (xhr.status === 200 ? resolve() : reject());
            xhr.onerror = reject;
            xhr.send(form);
        });
    }

    _render() {
        this.fileListDiv.innerHTML = '';
        this.allFiles.forEach((f, idx) => {
            const isImg = (f.type?.startsWith('image/') || f.mimeType?.startsWith('image/'));
            const url = f.id ? `${this.baseurlimage}${f.uploadPath}` : URL.createObjectURL(f);

            const row = document.createElement('div');
            row.className = 'flex items-center justify-between p-2 bg-gray-100 rounded mb-2';

            const left = document.createElement('div');
            left.className = 'flex items-center gap-2';

            if (isImg) {
                const img = document.createElement('img');
                img.src = url;
                img.className = 'w-12 h-12 object-cover rounded';
                left.appendChild(img);
            }

            const meta = document.createElement('div');
            const name = document.createElement('div');
            name.className = 'font-medium';
            name.textContent = f.name || f.originalName || '(tanpa nama)';
            const size = document.createElement('div');
            size.className = 'text-xs text-gray-500';
            const bytes = f.size ?? 0;
            size.textContent = `${(bytes / 1024).toFixed(1)} KB`;
            meta.appendChild(name);
            meta.appendChild(size);
            left.appendChild(meta);

            const right = document.createElement('div');
            right.className = 'flex items-center gap-3';

            const smallBar = document.createElement('div');
            smallBar.id = `progress-${idx}`;
            smallBar.className = 'w-32 bg-gray-200 rounded h-2 hidden';
            const smallFill = document.createElement('div');
            smallFill.className = 'bg-blue-500 h-2 rounded';
            smallFill.style.width = '0%';
            smallBar.appendChild(smallFill);

            const del = document.createElement('button');
            del.type = 'button';
            del.className = 'text-red-500';
            del.textContent = '❌';
            del.addEventListener('click', () => this.remove(idx));

            right.appendChild(del);
            right.appendChild(smallBar);

            row.appendChild(left);
            row.appendChild(right);

            this.fileListDiv.appendChild(row);
        });

        this._updateMsg();
    }

    _showProgress(totalFiles) {
        this.progressBarDiv.innerHTML = `
      <div class="w-full bg-gray-200 rounded h-4 mb-2">
        <div id="total-progress" class="bg-green-500 h-4 rounded text-xs text-white text-center" style="width:0%">0%</div>
      </div>
    `;
        this.totalFiles = totalFiles;
        this.doneCount = 0;
        // pastikan container terlihat
        this.progressBarDiv.classList.remove('hidden');
    }

    _updateProgress(idx, percent) {
        const bar = document.getElementById(`progress-${idx}`);
        if (bar) {
            bar.classList.remove('hidden');
            const fill = bar.querySelector('div');
            fill.style.width = `${percent}%`;
        }

        if (percent === 100) this.doneCount = Math.min(this.doneCount + 1, this.totalFiles);
        const totalBar = document.getElementById('total-progress');
        if (totalBar && this.totalFiles > 0) {
            const totalPercent = Math.round((this.doneCount / this.totalFiles) * 100);
            totalBar.style.width = `${totalPercent}%`;
            totalBar.textContent = `${totalPercent}%`;
        }
    }

    _hideProgress() {
        this.progressBarDiv.innerHTML = '';
        this.progressBarDiv.classList.add('hidden');
    }

    _updateMsg() {
        const total = this.allFiles.length;
        const remain = this.maxFileCount - total;
        if (!this.messageDiv) return;
        this.messageDiv.textContent = total >= this.maxFileCount
            ? `Maksimal ${this.maxFileCount} file.`
            : `${remain} file tersisa.`;
        this.messageDiv.className = total >= this.maxFileCount
            ? 'text-red-500 text-sm text-center py-2 px-3 rounded'
            : 'text-blue-500 text-sm text-center py-2 px-3 rounded';
        this.messageDiv.classList.remove('hidden');
    }
}
