Dear dev,

Instruksi untuk jalankan project ini:
1. Install Node.js
2. Buka terminal(cmd) lalu cd ke Path folder ini.
3. Jalankan 'npm update'. (import node_modules dari web (+- 480 MB))

--- Untuk debug ---
4.1. Jalankan 'npm run start'. (dalam file "package.json" ada property 'scripts' dengan property 'start', command ini akan menjalankan perintah di dalam 'start' yaitu 'node app.js').
4.2. Scan kode qr saat muncul di monitor anda(diusahakan untuk melakukan scan kode qr yang pertama).
4.3. Jika muncul text 'Client is ready!' maka service sudah siap untuk digunakan.

--- Untuk jalankan sebagai service ---
4.1. Untuk install service, Jalankan 'node service -i'.
4.2. Untuk mulai service, Jalankan 'node service -start'.

4.2.1. Jika service sudah dimulai buka file "/daemon/advbotwhatsapp.out.log".
4.2.2. Scan kode qr saat muncul di monitor anda(diusahakan untuk melakukan scan kode qr yang pertama).
4.2.3. Jika muncul text 'Client is ready!' maka service sudah siap untuk digunakan.

4.3. Untuk menghentikan service, Jalankan 'node service -stop'.
4.4. Untuk uninstall service, Jalankan 'node service -u'.

------- NOTE -------
1. Langkah 3 dan seterusnya harus dijalankan di path folder ini(lihat alamat folder dengan tekan Ctrl+L di file explorer).
2. Tahap 4.2.1 sampai 4.2.3 harus dilakukan tiap kali memulai service.
