export class UploadManager {
    constructor(fileListDiv, messageDiv, maxFileCount, uploadUrl, sessionId, existingFiles = []) {
        this.fileListDiv = fileListDiv;
        this.messageDiv = messageDiv;
        this.maxFileCount = maxFileCount;
        this.uploadUrl = uploadUrl;
        this.sessionId = sessionId;
        this.existingFiles = [...existingFiles];
        this.newFiles = [];
        this.allFiles = [...existingFiles];
        this.renderFileList();
    }

    addNewFiles(newFiles) {
        const remainingSlots = this.maxFileCount - this.allFiles.length;
        const filesToUpload = newFiles.slice(0, remainingSlots);

        if (filesToUpload.length === 0) {
            this.showMessage(`Maksimal ${this.maxFileCount} file telah tercapai.`, 'red');
            return;
        }

        this.newFiles.push(...filesToUpload);
        this.allFiles.push(...filesToUpload);
        this.renderFileList();
        this.startUpload();
    }

    reset(existingFiles = []) {
        this.existingFiles = [...existingFiles];
        this.newFiles = [];
        this.allFiles = [...existingFiles];
        this.renderFileList();
    }

    clearNewFiles() {
        this.newFiles = [];
        this.allFiles = [...this.existingFiles];
        this.renderFileList();
    }

    renderFileList() {
        this.fileListDiv.innerHTML = '';

        this.allFiles.forEach((file, index) => {
            const wrapper = document.createElement('div');
            wrapper.className = 'flex items-start justify-between p-3 bg-gray-100 rounded';
            wrapper.setAttribute("data-file-id", file.id || `new-${index}`);

            const info = document.createElement('div');
            info.innerHTML = `
                <div class="font-medium">${file.name || file.originalName}</div>
                <div class="text-sm text-gray-500">${(file.size / 1024).toFixed(1)} KB</div>
            `;

            const removeBtn = document.createElement('button');
            removeBtn.textContent = '❌';
            removeBtn.style.marginLeft = '10px';
            removeBtn.onclick = () => {
                const fileId = file.id;
                if (fileId) {
                    window.deleteFile(fileId); // Panggil fungsi global deleteFile
                }
                this.allFiles = this.allFiles.filter(f => f.id !== fileId && !f.name);
                this.renderFileList();
            };

            const previewWrapper = document.createElement('div');
            previewWrapper.className = 'mt-2 flex-shrink-0';

            if ((file.type || file.mimeType || '').startsWith('image/')) {
                const reader = new FileReader();
                reader.onload = () => {
                    const img = document.createElement('img');
                    img.src = reader.result;
                    img.style.width = '60px';
                    img.style.height = '60px';
                    img.style.objectFit = 'cover';
                    img.style.borderRadius = '4px';
                    previewWrapper.appendChild(img);
                };
                if (file instanceof File) {
                    reader.readAsDataURL(file);
                } else {
                    previewWrapper.innerHTML = `<img src="/uploads/${file.storedName}" style="width:60px;height:60px;object-fit:cover;border-radius:4px;">`;
                }
            }

            const statusWrapper = document.createElement('div');
            statusWrapper.id = `status-${index}`;
            statusWrapper.className = 'flex items-center mt-2 w-full';

            const progressContainer = document.createElement('div');
            progressContainer.id = `progress-container-${index}`;
            progressContainer.style.display = file.id ? 'none' : 'block';

            const progress = document.createElement('progress');
            progress.id = `progress-${index}`;
            progress.value = 0;
            progress.max = 100;
            progress.className = 'w-full h-2 rounded';

            const percentText = document.createElement('span');
            percentText.id = `percent-${index}`;
            percentText.textContent = "0%";
            percentText.className = 'ml-2 text-sm';

            progressContainer.appendChild(progress);
            progressContainer.appendChild(percentText);

            statusWrapper.appendChild(progressContainer);

            wrapper.appendChild(previewWrapper);
            wrapper.appendChild(info);
            wrapper.appendChild(removeBtn);
            wrapper.appendChild(statusWrapper);

            this.fileListDiv.appendChild(wrapper);
        });

        this.updateRemainingSlotsMessage();
    }

    updateRemainingSlotsMessage() {
        const total = this.allFiles.length;
        const remaining = this.maxFileCount - total;

        if (total >= this.maxFileCount) {
            this.messageDiv.textContent = `Anda telah mencapai maksimal ${this.maxFileCount} file.`;
            this.messageDiv.className = "text-red-500 mt-4";
        } else {
            this.messageDiv.textContent = `${remaining} file tersisa dari maksimal ${this.maxFileCount}.`;
            this.messageDiv.className = "text-blue-500 mt-4";
        }
    }

    showMessage(text, color = 'black') {
        this.messageDiv.textContent = text;
        this.messageDiv.className = `text-${color}-500 mt-4`;
    }

    startUpload() {
        if (this.newFiles.length === 0) {
            this.showMessage("Tidak ada file baru yang dipilih.", "red");
            return;
        }

        this.newFiles.forEach((file, index) => {
            this.uploadSingleFile(file, index);
        });
    }

    uploadSingleFile(file, index) {
        const formData = new FormData();
        formData.append("files", file);
        formData.append("sessionId", this.sessionId); // ✅ Gunakan session ID terbaru

        console.log("Uploading with Session ID:", this.sessionId); // ✅ Log untuk debugging

        const xhr = new XMLHttpRequest();
        xhr.open("POST", this.uploadUrl, true);

        const fileId = `new-${index}`;
        const progressContainer = document.getElementById(`progress-container-${fileId}`);
        const progress = document.getElementById(`progress-${index}`);
        const percentText = document.getElementById(`percent-${index}`);

        if (progressContainer) {
            progressContainer.style.display = 'block';
        }

        xhr.upload.addEventListener("progress", (e) => {
            if (e.lengthComputable) {
                const percent = Math.round((e.loaded / e.total) * 100);
                if (progress) progress.value = percent;
                if (percentText) percentText.textContent = `${percent}%`;
            }
        });

        xhr.onload = () => {
            if (xhr.status >= 200 && xhr.status < 300) {
                this.showMessage("File berhasil diupload.", "green");
            } else {
                this.showMessage("Gagal mengupload file.", "red");
            }
        };

        xhr.onerror = () => {
            this.showMessage("Network error saat upload.", "red");
        };

        xhr.send(formData);
    }

    getFileCount() {
        return this.allFiles.length;
    }
}