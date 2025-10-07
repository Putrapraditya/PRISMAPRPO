// custom-fileinput.js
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

    // ==== Deteksi kamera (tanpa UI stream) ====
    async function hasCamera() {
        try {
            if (navigator.mediaDevices?.enumerateDevices) {
                const devs = await navigator.mediaDevices.enumerateDevices();
                if (devs.some(d => d.kind === "videoinput")) return true;
            }
            // Beberapa iOS Safari tidak melaporkan devices sebelum permission;
            // jangan paksa permission, cukup fallback.
            return false;
        } catch {
            return false;
        }
    }

    // ==== Render kontrol kustom untuk satu input ====
    function enhance(input) {
        if (!input || input._enhanced) return;
        input._enhanced = true;

        // Wrapper tampilan (mirip native bar + ikon)
        const wrap = document.createElement("div");
        wrap.className =
            "flex items-center gap-2 rounded-lg border border-gray-300 px-2 py-1 text-sm";

        // Tombol: Choose File (upload)
        const btnFile = document.createElement("button");
        btnFile.type = "button";
        btnFile.className =
            "flex h-8 w-8 shrink-0 items-center justify-center rounded border border-gray-300 hover:bg-gray-50";
        btnFile.innerHTML = `<i data-lucide="upload" class="h-4 w-4"></i>`;
        btnFile.title = "Choose File";

        // Tombol: Open Camera
        const btnCam = document.createElement("button");
        btnCam.type = "button";
        btnCam.className =
            "flex h-8 w-8 shrink-0 items-center justify-center rounded border border-gray-300 hover:bg-gray-50";
        btnCam.innerHTML = `<i data-lucide="camera" class="h-4 w-4"></i>`;
        btnCam.title = "Open Camera";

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

        // (Re)render ikon Lucide jika ada
        if (window.lucide?.createIcons) {
            window.lucide.createIcons({ attrs: { class: "h-4 w-4" } });
        }

        // Event: pilih file biasa
        btnFile.addEventListener("click", () => {
            input.removeAttribute("capture");
            input.click();
        });

        // Event: buka kamera (semua device)
        btnCam.addEventListener("click", async () => {
            const cameraOk = await hasCamera();
            if (!cameraOk) {
                notify("Kamera tidak ditemukan. Membuka file picker sebagai gantinya.");
                input.removeAttribute("capture");
                input.click();
                return;
            }
            // iOS/Android perlu accept image/* + capture=environment
            input.setAttribute("accept", "image/*");
            input.setAttribute("capture", "environment");
            input.click();
            // kembalikan agar klik manual berikutnya tetap normal
            setTimeout(() => input.removeAttribute("capture"), 0);
        });

        // Update nama file
        input.addEventListener("change", () => {
            const f = input.files && input.files[0];
            nameSpan.textContent = f ? f.name : "No file chosen";
        });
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

    // Optional: observe elemen baru ditambahkan dinamis
    const mo = new MutationObserver(() => initAll());
    mo.observe(document.documentElement, { childList: true, subtree: true });
})();
