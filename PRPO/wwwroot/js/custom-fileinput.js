// custom-fileinput.js (final patched + camera permission + desktop capture)
(function () {
    // ==== Utility: toast notif sederhana ====
    function notify(msg) {
        let box = document.createElement("div");
        box.textContent = msg;
        box.style.position = "fixed";
        box.style.left = "50%";
        box.style.bottom = "24px";
        box.style.transform = "translateX(-50%)";
        box.style.background = "#111827";
        box.style.color = "white";
        box.style.fontSize = "14px";
        box.style.padding = "10px 14px";
        box.style.borderRadius = "10px";
        box.style.boxShadow = "0 6px 24px rgba(0,0,0,.2)";
        box.style.zIndex = "99999";
        document.body.appendChild(box);
        setTimeout(() => box.remove(), 2200);
    }

    // ==== Helpers kamera ====
    const isMobileUA = () => /iPad|iPhone|iPod|Android/i.test(navigator.userAgent || "");

    async function queryCameraPermissionState() {
        try {
            if (!("permissions" in navigator)) return null;
            // Beberapa browser pakai "camera", beberapa "microphone"/"camera" hanya via getUserMedia prompt.
            const st = await navigator.permissions.query({ name: "camera" });
            return st.state; // "granted" | "denied" | "prompt"
        } catch {
            return null; // tidak didukung
        }
    }

    function stopStream(stream) {
        try { stream?.getTracks()?.forEach(t => t.stop()); } catch { }
    }

    // Buat modal preview kamera + capture
    function openCameraModal(input, stream, facingMode) {
        // Wrapper overlay
        const overlay = document.createElement("div");
        overlay.className = "fixed inset-0 z-[99998] bg-black/50 flex items-center justify-center p-4";
        overlay.setAttribute("role", "dialog");
        overlay.setAttribute("aria-modal", "true");

        // Modal
        const modal = document.createElement("div");
        modal.className = "w-full max-w-md rounded-2xl bg-white shadow-xl overflow-hidden";

        // Header
        const header = document.createElement("div");
        header.className = "flex items-center justify-between px-4 py-3 border-b";
        header.innerHTML = `
            <div class="font-medium">Ambil Foto</div>
            <button type="button" class="rounded p-2 hover:bg-gray-100" aria-label="Tutup" data-close>
                ✕
            </button>
        `;

        // Body
        const body = document.createElement("div");
        body.className = "p-4 space-y-3";
        const video = document.createElement("video");
        video.autoplay = true;
        video.playsInline = true; // iOS
        video.muted = true;
        video.className = "w-full rounded-lg bg-black";
        video.srcObject = stream;

        const tips = document.createElement("div");
        tips.className = "text-xs text-gray-500";
        tips.textContent = facingMode === "environment"
            ? "Gunakan kamera belakang untuk hasil terbaik."
            : "Gunakan kamera depan.";

        // Footer
        const footer = document.createElement("div");
        footer.className = "flex items-center justify-between gap-2 px-4 py-3 border-t";

        const flipBtn = document.createElement("button");
        flipBtn.type = "button";
        flipBtn.className = "px-3 py-2 rounded-lg border hover:bg-gray-50";
        flipBtn.textContent = "Ganti Kamera";

        const captureBtn = document.createElement("button");
        captureBtn.type = "button";
        captureBtn.className = "px-4 py-2 rounded-lg bg-indigo-600 text-white hover:bg-indigo-700";
        captureBtn.textContent = "Ambil Foto";

        footer.appendChild(flipBtn);
        footer.appendChild(captureBtn);

        body.appendChild(video);
        body.appendChild(tips);

        modal.appendChild(header);
        modal.appendChild(body);
        modal.appendChild(footer);
        overlay.appendChild(modal);
        document.body.appendChild(overlay);

        // Tutup modal helper
        function closeModal() {
            stopStream(stream);
            overlay.remove();
        }

        header.querySelector("[data-close]").addEventListener("click", closeModal);
        overlay.addEventListener("click", (e) => { if (e.target === overlay) closeModal(); });

        // Flip kamera (hanya kalau device punya front/back)
        flipBtn.addEventListener("click", async () => {
            // Coba toggle facingMode
            const nextFacing = (facingMode === "environment") ? "user" : "environment";
            try {
                const newStream = await navigator.mediaDevices.getUserMedia({
                    video: { facingMode: { ideal: nextFacing } },
                    audio: false
                });
                stopStream(stream);
                stream = newStream;
                video.srcObject = newStream;
                facingMode = nextFacing;
                tips.textContent = nextFacing === "environment"
                    ? "Gunakan kamera belakang untuk hasil terbaik."
                    : "Gunakan kamera depan.";
            } catch (err) {
                notify("Tidak bisa mengganti kamera.");
                console.error(err);
            }
        });

        // Capture -> convert ke File dan set ke input.files
        captureBtn.addEventListener("click", async () => {
            try {
                const track = stream.getVideoTracks()[0];
                const settings = track.getSettings ? track.getSettings() : {};
                const w = settings.width || video.videoWidth || 1280;
                const h = settings.height || video.videoHeight || 720;

                const canvas = document.createElement("canvas");
                canvas.width = w;
                canvas.height = h;
                const ctx = canvas.getContext("2d");
                ctx.drawImage(video, 0, 0, w, h);

                // toBlob (JPEG kualitas sedang)
                const blob = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", 0.85));
                if (!blob) {
                    notify("Gagal memproses foto.");
                    return;
                }

                // Buat File dan set ke input.files
                const fileName = `camera_${new Date().toISOString().replace(/[:.]/g, "-")}.jpg`;
                const file = new File([blob], fileName, { type: "image/jpeg" });
                const dt = new DataTransfer();
                dt.items.add(file);
                input.files = dt.files;

                // Trigger change agar UI label update
                input.dispatchEvent(new Event("change", { bubbles: true }));
                closeModal();
                notify("Foto diambil.");
            } catch (err) {
                console.error(err);
                notify("Terjadi kesalahan saat mengambil foto.");
            }
        });
    }

    // ==== Deteksi kamera (dengan fallback aman untuk http) ====
    async function hasCamera() {
        const md = navigator.mediaDevices;
        const mobile = isMobileUA();

        if (!window.isSecureContext) {
            // Non-HTTPS: tidak boleh akses kamera via getUserMedia
            return mobile || !!(md && typeof md.enumerateDevices === "function");
        }

        if (!md) return mobile;

        if (typeof md.enumerateDevices === "function") {
            try {
                const devs = await md.enumerateDevices();
                if (devs.some(d => d.kind === "videoinput")) return true;
            } catch { /* ignore */ }
        }
        // Last resort: coba minta media (akan prompt)
        if (typeof md.getUserMedia === "function") {
            try {
                const s = await md.getUserMedia({ video: true });
                stopStream(s);
                return true;
            } catch {
                return false;
            }
        }
        return mobile;
    }

    // ==== Render kontrol kustom untuk satu input ====
    function enhance(input) {
        if (!input || input._enhanced) return;
        input._enhanced = true;

        // Simpan nilai awal atribut
        const originalAccept = input.getAttribute("accept");
        const originalCapture = input.getAttribute("capture");

        const restoreInputAttrs = () => {
            if (originalAccept !== null) input.setAttribute("accept", originalAccept);
            else input.removeAttribute("accept");
            if (originalCapture !== null) input.setAttribute("capture", originalCapture);
            else input.removeAttribute("capture");
        };

        // Wrapper tampilan
        const wrap = document.createElement("div");
        wrap.className =
            "mt-1 flex w-full items-center gap-2 rounded-lg border border-gray-300 bg-white px-2 py-1 text-sm";

        // Tombol: Choose File (upload)
        const btnFile = document.createElement("button");
        btnFile.type = "button";
        btnFile.className =
            "flex h-8 w-8 shrink-0 items-center justify-center rounded border border-gray-300 hover:bg-gray-50";
        btnFile.innerHTML = `<i data-lucide="upload" class="h-4 w-4"></i>`;
        btnFile.title = "Choose File";
        btnFile.setAttribute("aria-label", "Pilih berkas");

        // Tombol: Open Camera
        const btnCam = document.createElement("button");
        btnCam.type = "button";
        btnCam.className =
            "flex h-8 w-8 shrink-0 items-center justify-center rounded border border-gray-300 hover:bg-gray-50";
        btnCam.innerHTML = `<i data-lucide="camera" class="h-4 w-4"></i>`;
        btnCam.title = "Open Camera";
        btnCam.setAttribute("aria-label", "Buka kamera");

        // Label nama file
        const nameSpan = document.createElement("span");
        nameSpan.className = "truncate text-gray-600";
        nameSpan.textContent = "No file chosen";

        // Sisipkan sebelum input, lalu sembunyikan input
        input.style.display = "none";
        input.parentNode.insertBefore(wrap, input);
        wrap.appendChild(btnFile);
        wrap.appendChild(btnCam);
        wrap.appendChild(nameSpan);
        wrap.appendChild(input); // tetap di DOM untuk form submit

        // Render ikon Lucide jika ada
        if (window.lucide?.createIcons) {
            window.lucide.createIcons({ attrs: { class: "h-4 w-4" } });
        }

        // Sembunyikan tombol kamera jika benar2 tidak ada dukungan
        const hasMediaDevices = !!navigator.mediaDevices;
        if (!hasMediaDevices && !isMobileUA()) {
            btnCam.style.display = "none";
            btnCam.setAttribute("aria-hidden", "true");
        }

        // Event: pilih file biasa
        btnFile.addEventListener("click", () => {
            restoreInputAttrs();
            input.click();
        });

        // Event: buka kamera
        btnCam.addEventListener("click", async () => {
            const cameraAvailable = await hasCamera();
            const secure = window.isSecureContext;

            // ===== Path 1: Secure context + dukung getUserMedia -> pakai modal preview (desktop & mobile modern)
            if (secure && navigator.mediaDevices?.getUserMedia && cameraAvailable) {
                try {
                    // Coba respect preferensi belakang dulu (environment)
                    const facingPref = isMobileUA() ? "environment" : "user";
                    // Hint permission: akan prompt jika state "prompt"
                    const perm = await queryCameraPermissionState(); // bisa null kalau tak didukung
                    // (Tidak perlu lakukan apapun selain memanggil getUserMedia untuk memicu prompt)

                    const stream = await navigator.mediaDevices.getUserMedia({
                        video: { facingMode: { ideal: facingPref } },
                        audio: false
                    });
                    openCameraModal(input, stream, facingPref);
                    return;
                } catch (err) {
                    console.error(err);
                    // Jika gagal (denied / error), fallback ke file picker kamera
                    notify("Tidak bisa membuka kamera langsung. Gunakan pemilih berkas.");
                }
            }

            // ===== Path 2: Fallback file picker (HP akan menawarkan kamera)
            const mobile = isMobileUA();
            if (!cameraAvailable && !mobile) {
                notify("Kamera tidak ditemukan. Silakan pilih berkas secara manual.");
            }
            input.setAttribute("accept", "image/*");
            input.setAttribute("capture", "environment");
            input.click();

            // Fallback restore jika user batal & browser tak emit 'change'
            if (input._restoreTimer) clearTimeout(input._restoreTimer);
            input._restoreTimer = setTimeout(() => {
                restoreInputAttrs();
                input._restoreTimer = null;
            }, 4000);
        });

        // Update nama file & restore atribut
        input.addEventListener("change", () => {
            if (input._restoreTimer) {
                clearTimeout(input._restoreTimer);
                input._restoreTimer = null;
            }

            if (input.files && input.files.length > 1) {
                nameSpan.textContent = `${input.files.length} file dipilih`;
            } else {
                const f = input.files && input.files[0];
                nameSpan.textContent = f ? f.name : "No file chosen";
            }

            restoreInputAttrs();
        });

        // Sinkronisasi disabled state
        const syncDisabled = () => {
            const isDisabled = input.disabled;
            btnFile.disabled = isDisabled;
            btnCam.disabled = isDisabled;
            wrap.classList.toggle("opacity-60", isDisabled);
            wrap.classList.toggle("pointer-events-none", isDisabled);
        };
        syncDisabled();
        const attrObserver = new MutationObserver(() => syncDisabled());
        attrObserver.observe(input, { attributes: true, attributeFilter: ["disabled"] });
    }

    // ==== Init untuk semua input[type=file].custom-file ====
    function initAll() {
        document
            .querySelectorAll('input[type="file"].custom-file')
            .forEach(enhance);
    }

    // DOM ready
    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", initAll);
    } else {
        initAll();
    }

    // Observe elemen baru (hindari re-enhance via flag _enhanced)
    const mo = new MutationObserver(() => initAll());
    mo.observe(document.documentElement, { childList: true, subtree: true });
})();