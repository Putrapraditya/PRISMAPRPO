// uploadManager.js
export class UploadManager {
    constructor(fileListDiv, messageDiv, progressBarDiv, maxFileCount, uploadUrl, SyncFileurl, CekSessionId, Baseurlimage, sessionId, existingFiles = []) {
        this.fileListDiv = fileListDiv;
        this.messageDiv = messageDiv;
        this.progressBarDiv = progressBarDiv;
        this.maxFileCount = maxFileCount;
        this.uploadUrl = uploadUrl;
        this.syncFileRul = SyncFileurl;
        this.ceksessionid = CekSessionId;
        this.baseurlimage = Baseurlimage;
        this.sessionId = sessionId;
        this.reset(existingFiles);
    }

    #showMsg(text, color) {
        this.messageDiv.textContent = text;
        this.messageDiv.className = `text-${color}-500`;
    }
    /* public -------------------------------------------------------------- */
    addFiles(files) {
        const remain = this.maxFileCount - this.allFiles.length;
        const toAdd = [...files].slice(0, remain);
        if (!toAdd.length) return this.#showMsg(`Maksimal ${this.maxFileCount} file.`, 'red');

        this.newFiles.push(...toAdd);
        this.allFiles.push(...toAdd);
        this.#render();
    }

    reset(existingFiles = []) {
        this.existingFiles = [...existingFiles]; // dari DB
        this.allFiles = [...existingFiles];
        this.newFiles = [];                 // file baru yg belum diupload
        this.#render();
        this.#hideProgress();
    }

    remove(index) {
        const file = this.allFiles[index];
        if (file.id) {
            // file lama -> tandai untuk dihapus
            this.existingFiles = this.existingFiles.filter(f => f.id !== file.id);
        } else {
            // file baru
            this.newFiles = this.newFiles.filter(f => f !== file);
        }
        this.allFiles.splice(index, 1);
        this.#render();
    }

    async edit() {
        // 1. Hapus file lama yang tidak ada lagi di allFiles
        const keepIds = this.allFiles.filter(f => f.id).map(f => f.id);
        await fetch(this.syncFileRul, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ sessionId: this.sessionId, keepIds })
        });

        // 2. Upload file baru satu-persatu dengan progress
        if (!this.newFiles.length) {
            this.#showMsg('Perubahan disimpan.', 'green');
            return;
        }

        this.#showProgress(this.newFiles.length);
        for (let i = 0; i < this.newFiles.length; i++) {
            await this.#uploadSingle(this.newFiles[i], i);
        }

        this.#hideProgress();
        this.#showMsg('Semua file berhasil diupload.', 'green');

        // reload list
        await this.loadExisting();
    }

    async loadExisting() {
        const res = await fetch(`${this.ceksessionid}?sessionId=${this.sessionId}`);
        const data = await res.json();
        this.reset(data.files);
    }

    /* private ------------------------------------------------------------- */
    async #uploadSingle(file, idx) {
        const form = new FormData();
        form.append('files', file);
        form.append('sessionId', this.sessionId);

        const xhr = new XMLHttpRequest();
        xhr.open('POST', this.uploadUrl);

        xhr.upload.onprogress = (e) => {
            if (e.lengthComputable) {
                const percent = Math.round((e.loaded / e.total) * 100);
                this.#updateProgress(idx, percent);
            }
        };

        return new Promise((resolve, reject) => {
            xhr.onload = () => (xhr.status === 200 ? resolve() : reject());
            xhr.onerror = reject;
            xhr.send(form);
        });
    }

    #render() {
        this.fileListDiv.innerHTML = '';
        this.allFiles.forEach((f, idx) => {
            const div = document.createElement('div');
            div.className = 'flex items-center justify-between p-2 bg-gray-100 rounded mb-2';
            div.innerHTML = `
                <div class="flex items-center gap-2">
                    ${(f.type?.startsWith('image/') || f.mimeType?.startsWith('image/'))
                    ? `<img src="${f.id ? this.baseurlimage + f.uploadPath : URL.createObjectURL(f)}" class="w-12 h-12 object-cover rounded"/>`
                    : ''}
                    <div>
                        <div class="font-medium">${f.name || f.originalName}</div>
                        <div class="text-xs text-gray-500">${(f.size / 1024).toFixed(1)} KB</div>
                    </div>
                </div>
                <button class="text-red-500" onclick="uploadManager.remove(${idx})">❌</button>
                <div class="w-full bg-gray-200 rounded h-2 mt-1 hidden" id="progress-${idx}">
                    <div class="bg-blue-500 h-2 rounded" style="width:0%"></div>
                </div>
            `;
            this.fileListDiv.appendChild(div);
        });
        this.#updateMsg();
    }

    #showProgress(totalFiles) {
        this.progressBarDiv.innerHTML = `
            <div class="w-full bg-gray-200 rounded h-4 mb-2">
                <div id="total-progress" class="bg-green-500 h-4 rounded text-xs text-white text-center" style="width:0%">0%</div>
            </div>
        `;
        this.totalFiles = totalFiles;
        this.uploaded = 0;
    }

    #updateProgress(idx, percent) {
        const bar = document.querySelector(`#progress-${idx}`);
        if (bar) {
            bar.classList.remove('hidden');
            bar.querySelector('div').style.width = `${percent}%`;
        }

        // total progress
        const single = 100 / this.totalFiles;
        this.uploaded = this.uploaded + (percent === 100 ? single : 0);
        const totalPercent = Math.min(Math.round(this.uploaded), 100);
        const totalBar = document.getElementById('total-progress');
        if (totalBar) {
            totalBar.style.width = `${totalPercent}%`;
            totalBar.textContent = `${totalPercent}%`;
        }
    }

    #hideProgress() {
        this.progressBarDiv.innerHTML = '';
    }

    #updateMsg() {
        const total = this.allFiles.length;
        const remain = this.maxFileCount - total;
        this.messageDiv.textContent = total >= this.maxFileCount
            ? `Maksimal ${this.maxFileCount} file.`
            : `${remain} file tersisa.`;
        this.messageDiv.className = total >= this.maxFileCount ? 'text-red-500' : 'text-blue-500';
    }

 
}
