// viewer.js
export class FileViewer {
    constructor(containerId, baseUrl, sessionId, checkUrl) {
        this.container = document.getElementById(containerId);
        this.baseUrl = baseUrl;
        this.sessionId = sessionId;
        this.checkUrl = checkUrl;

        this.files = [];
        this.loadFiles();
    }

    async loadFiles() {
        const res = await fetch(`${this.checkUrl}?sessionId=${this.sessionId}`);
        const data = await res.json();
        this.files = data.files || [];
        this.renderList();
    }

    renderList() {
        this.container.innerHTML = '';

        // jika kosong
        if (!this.files.length) {
            this.container.innerHTML = /*html*/`
            <div class="text-center py-10">
                <img src="${this.baseUrl}/Assets/No-data-found.svg"
                     class="w-60 h-60 mx-auto mb-4"
                     alt="No data">
            </div>
        `;
            return;
        }


        this.files.forEach((f, idx) => {
            const imgSrc = `${this.baseUrl}${f.uploadPath}`;
            const row = document.createElement('div');
            row.className = 'flex items-center justify-between p-3 bg-gray-50 rounded-lg mb-2';
            row.innerHTML = /*html*/`
                <div class="flex items-center gap-3">
                    <img src="${imgSrc}" class="w-16 h-16 object-cover rounded" />
                    <div>
                        <p class="text-sm font-medium text-gray-800 truncate max-w-[200px]">${f.originalName}</p>
                        <p class="text-xs text-gray-500">${(f.size / 1024).toFixed(1)} KB</p>
                    </div>
                </div>

                <div class="flex gap-2">
                    <button id="preview-btn" class="text-white bg-blue-700 hover:bg-blue-800 focus:ring-4 focus:ring-blue-300 font-medium rounded-lg text-sm px-5 py-2.5 me-2 mb-2" data-idx="${idx}">
                     View
                    </button>
                    <a href="${imgSrc}" download="${f.originalName}">
                       <button class="text-white bg-blue-700 hover:bg-blue-800 focus:ring-4 focus:ring-blue-300 font-medium rounded-lg text-sm px-5 py-2.5 me-2 mb-2">
                      Download
                      </button>
                    </a>
                </div>
            `;
            this.container.appendChild(row);
        });

        // open preview modal
        this.container.querySelectorAll('#preview-btn').forEach(btn =>
            btn.addEventListener('click', e => {
                const idx = parseInt(e.target.dataset.idx, 10);
                this.openPreviewModal(this.files[idx]);
            })
        );
    }

    openPreviewModal(file) {
        const src = `${this.baseUrl}${file.uploadPath}`;
        document.getElementById('preview-img').src = src;
        document.getElementById('preview-title').textContent = file.originalName;
        document.getElementById('preview-download').href = src;
        document.getElementById('preview-download').download = file.originalName;
        document.getElementById('image-preview-modal').classList.remove('hidden');
    }
}

// close preview modal
['close-preview-top', 'close-preview-bottom'].forEach(id =>
    document.getElementById(id).addEventListener('click', () =>
        document.getElementById('image-preview-modal').classList.add('hidden')
    )
);