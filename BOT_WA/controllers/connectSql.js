// connectSql.js
const fs = require('fs');
const path = require('path');
const { Sequelize } = require('sequelize');
const WriteToFile = require('./logs');

const configPath = path.join(process.cwd(), 'setting.json');
const raw = JSON.parse(fs.readFileSync(configPath, 'utf8'));

// --- Auto-parse host ---
// Mendukung:
// - "10.10.0.53,55555"
// - "10.10.0.53\\SQLEXPRESS"
// - host + port terpisah di JSON
let host = raw.sqlLogin.host;
let port = raw.sqlLogin.port;
let instanceName = null;

if (host.includes(',')) {
  const [h, p] = host.split(',');
  host = h.trim();
  port = parseInt(p.trim(), 10);
}

if (host.includes('\\')) {
  const [h, inst] = host.split('\\');
  host = h.trim();
  instanceName = inst.trim();
  // jika instanceName dipakai, biasanya port diabaikan oleh driver
}

const sequelize = new Sequelize(
  raw.sqlLogin.table,         // database
  raw.sqlLogin.User,          // user
  raw.sqlLogin.Password,      // pass
  {
    host,
    // gunakan port hanya jika TIDAK memakai instanceName
    ...(instanceName ? {} : { port: Number(port) || 1433 }),
    dialect: raw.sqlLogin.dialect || 'mssql',
    logging: false,
    pool: { max: 10, min: 0, acquire: 30000, idle: 10000 },

    // Penting untuk SQL Server modern / self-signed:
    dialectOptions: {
      options: {
        // Jika server pakai named instance:
        ...(instanceName ? { instanceName } : {}),
        // Sering dibutuhkan di on-premise:
        encrypt: false,                 // set true jika server mewajibkan TLS
        trustServerCertificate: true,   // true jika sertifikat bukan CA resmi
        requestTimeout: 30000,
        enableArithAbort: true
      }
    },
    // Timeout handshake ke DB
    define: { timestamps: false }
  }
);

async function connectWithRetry(attempt = 1) {
  try {
    await sequelize.authenticate();
    console.log('✅ Connected to database successfully!');
  } catch (err) {
    const msg = `Attempt ${attempt} - Unable to connect: ${err?.message}`;
    console.error(msg);
    // log error code detail dari tedious (jika ada)
    if (err?.original) {
      console.error('Driver code:', err.original.code, 'Number:', err.original.number);
      WriteToFile('Sequelize original error', JSON.stringify({
        code: err.original.code,
        number: err.original.number,
        message: err.original.message
      }));
    }
    WriteToFile('Sequelize connect error', msg);

    // backoff sederhana
    const delay = Math.min(15000, 3000 * attempt);
    console.log(`Retrying in ${delay / 1000}s...`);
    setTimeout(() => connectWithRetry(attempt + 1), delay);
  }
}

connectWithRetry();

module.exports = sequelize;
