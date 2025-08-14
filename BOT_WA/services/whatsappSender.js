// whatsappSender.js
const { Client, LocalAuth, MessageMedia } = require('whatsapp-web.js');
const qrcode = require('qrcode-terminal');
const path = require('path');
const fs = require('fs');
const WriteToFile = require('../controllers/logs');
const SEQUELIZE = require('../controllers/connectSql');
const config = require(path.join(process.cwd(), 'setting.json'));

// RegEx untuk mention seperti @62812xxxxxxx (9-16 digit)
const MENTION_REGEX = /@(\d{9,16})/g;

// Path Chrome (portable)
const chromePath = path.join(process.cwd(), 'chrome-win', 'chrome.exe');

const client = new Client({
  authStrategy: new LocalAuth({ dataPath: './session' }),
  puppeteer: {
    executablePath: chromePath,
    headless: true,
    args: ['--no-sandbox', '--disable-setuid-sandbox']
  }
});

// --- UTIL DB ---
async function updateMsg(id, status, err = '') {
  try {
    const s = `
      UPDATE ${config.sqlLogin.table}..Trx_SendMessage
      SET bSend = :status,
          ErrorMsg = :err,
          TimeSend = GETDATE()
      WHERE Id = :id
    `;
    const safeErr = (err?.toString() || '').replace(/'/g, '');
    await SEQUELIZE.query(s, {
      replacements: { status, err: safeErr, id }
    });
  } catch (e) {
    WriteToFile('Error updateMsg: ' + (e.stack || e.message));
  }
}

async function cekPendingMsg() {
  try {
    const s = `
      SELECT *
      FROM ${config.sqlLogin.table}..Trx_SendMessage
      WHERE bSend = ${config.pendingMsg.get}
    `;
    return await SEQUELIZE.query(s);
  } catch (error) {
    WriteToFile('Error cekPendingMsg: ' + (error.stack || error.message));
    return [[]];
  }
}

async function saveReceivedMsg(IdClient, IdRoom, msg) {
  try {
    const s = `EXEC ${config.sqlLogin.table}.dbo.saveReceivedmsg :IdClient, :IdRoom, :msg`;
    return await SEQUELIZE.query(s, {
      replacements: { IdClient, IdRoom, msg: msg ?? '' }
    });
  } catch (error) {
    WriteToFile('Error saveReceivedMsg: ' + (error.stack || error.message));
    return [[]];
  }
}

async function getAndBroadcastMessages(broadcast) {
  try {
    const s = `
      SELECT TOP 20 Id, IdClient, Pesan, bSend, ErrorMsg, TimeSend, Mentions, Attachment
      FROM ${config.sqlLogin.table}..Trx_SendMessage
      ORDER BY Id DESC
    `;
    const [messages] = await SEQUELIZE.query(s);
    broadcast(JSON.stringify({ type: 'messages', payload: messages || [] }));
  } catch (error) {
    const errorMessage = 'Error getting and broadcasting messages: ' + (error.stack || error.message);
    WriteToFile(errorMessage);
    broadcast(JSON.stringify({ type: 'error', payload: 'Could not fetch message logs.' }));
  }
}

// --- PARSING MENTIONS DEFENSIF ---
function extractMentionNumbers(text) {
  if (!text || typeof text !== 'string') return [];
  const found = [];
  // Pakai regex baru tiap kali untuk menghindari state lastIndex tak terduga
  const rx = new RegExp(MENTION_REGEX.source, 'g');
  for (const m of text.matchAll(rx)) {
    if (m && m[1]) found.push(m[1]);
  }
  return found;
}

function normalizeWaId(idOrNumber) {
  if (!idOrNumber || typeof idOrNumber !== 'string') return null;
  const trimmed = idOrNumber.trim();
  if (!trimmed) return null;
  // Jika sudah mengandung domain (@c.us atau @g.us) biarkan
  if (/@(c|g)\.us$/.test(trimmed)) return trimmed;
  // Default ke chat pribadi
  return `${trimmed}@c.us`;
}

async function sendPendingMsg(rows) {
  for (const row of rows) {
    try {
      if (!row) {
        WriteToFile('[WARN] Row undefined/null, skip');
        continue;
      }

      // Kolom nullable: Pesan, Mentions, Attachment, TimeSend, ErrorMsg
      const rawIdClient = row.IdClient ?? '';
      const number = normalizeWaId(rawIdClient);

      if (!number) {
        WriteToFile(`[ERROR] Invalid IdClient in Trx_SendMessage, skipping: ${JSON.stringify(row)}`);
        await updateMsg(row.Id, -1, 'Invalid IdClient');
        continue;
      }

      // Ambil chat
      const chat = await client.getChatById(number);

      // Siapkan pesan & lampiran
      let pesan = (row.Pesan ?? '').toString();
      if (!pesan.trim()) pesan = '[Pesan kosong]';

      const attachmentPath = (row.Attachment ?? '').toString().trim();
      const rawMentions = (row.Mentions ?? '').toString();

      // Parse mention dari teks @628xxx... dan dari kolom Mentions (dipisah ';')
      const numbersFromText = extractMentionNumbers(pesan); // array string angka
      const mentionIdsFromDb = rawMentions
        ? rawMentions
            .split(';')
            .map(x => x.trim())
            .filter(Boolean)
        : [];

      // Normalisasi mention IDs (harus @c.us)
      const normalizedDbIds = mentionIdsFromDb
        .map(normalizeWaId)
        .filter(x => x && x.endsWith('@c.us'));

      // Final: hanya yang muncul di teks & berbasis @c.us
      const finalMentionIds = normalizedDbIds.filter(id =>
        numbersFromText.includes(id.split('@')[0])
      );

      const options = {};
      if (finalMentionIds.length > 0) {
        try {
          const mentionContacts = await Promise.all(
            finalMentionIds.map(id => client.getContactById(id))
          );
          options.mentions = mentionContacts.filter(Boolean);
        } catch (e) {
          // Jangan gagalkan pengiriman hanya karena gagal resolve contact
          WriteToFile('Warn resolve mentions: ' + (e.stack || e.message));
        }
      }

      if (attachmentPath && fs.existsSync(attachmentPath)) {
        const media = MessageMedia.fromFilePath(attachmentPath);
        options.caption = pesan;
        await client.sendMessage(chat.id._serialized, media, options);
        console.log('✅ File terkirim ke', number);
      } else {
        await client.sendMessage(chat.id._serialized, pesan, options);
        console.log('✅ Pesan terkirim ke', number);
      }

      await updateMsg(row.Id, config.pendingMsg.set, '');
    } catch (error) {
      WriteToFile('Error kirim pesan: ' + (error.stack || error.message));
      // Pastikan Id ada
      if (row && typeof row.Id !== 'undefined') {
        await updateMsg(row.Id, -1, error.message || error.toString());
      }
    }
  }
}

function startService({ setBotStatus, setQrCode, broadcast }) {
  // Tangkap unhandled rejection supaya nggak “lepas”
  process.on('unhandledRejection', (reason, p) => {
    const msg = `UNHANDLED REJECTION: ${reason && (reason.stack || reason)}`;
    WriteToFile(msg);
    broadcast(JSON.stringify({ type: 'error', payload: 'Unhandled Rejection: lihat log server.' }));
  });

  client.on('qr', qr => {
    console.log('🔐 Scan QR ini:');
    qrcode.generate(qr, { small: true });
    setQrCode(qr);
    setBotStatus('QR Code generated. Waiting for scan.');
  });

  client.on('auth_failure', msg => {
    const errorMessage = `Authentication failure: ${msg}`;
    setBotStatus(errorMessage);
    WriteToFile(errorMessage);
    broadcast(JSON.stringify({ type: 'error', payload: errorMessage }));
  });

  client.on('ready', () => {
    console.log('✅ WhatsApp Client siap');
    setQrCode('');
    setBotStatus('Connected');

    // Initial fetch & broadcast
    getAndBroadcastMessages(broadcast);

    // Loop tiap 5 detik
    setInterval(async () => {
      try {
        const [rows] = await cekPendingMsg();
        if (Array.isArray(rows) && rows.length > 0) {
          await sendPendingMsg(rows);
        }
        await getAndBroadcastMessages(broadcast);
      } catch (e) {
        WriteToFile('Interval error: ' + (e.stack || e.message));
      }
    }, 5000);
  });

  client.on('message', async msg => {
    try {
      const chat = await msg.getChat();
      const idClient = msg.id?.remote ?? '';
      const idRoom = chat?.id?._serialized ?? '';
      const body = msg.body ?? '';

      const [rows] = await saveReceivedMsg(idClient, idRoom, body);
      if (Array.isArray(rows) && rows.length > 0) {
        await sendPendingMsg(rows);
      }
    } catch (error) {
      const errorMessage = `Error handle message: ${error.stack || error.message}`;
      WriteToFile(errorMessage);
      setBotStatus(`Error: ${error.message}`);
      broadcast(JSON.stringify({ type: 'error', payload: `Error: ${error.message}` }));
    }
  });

  client.on('disconnected', reason => {
    const message = `Client was logged out: ${reason}`;
    WriteToFile(message);
    setBotStatus(`Disconnected: ${reason}`);
    broadcast(JSON.stringify({ type: 'disconnected', payload: message }));
    client.initialize();
  });

  client.initialize();
  setBotStatus('Initializing');
}

module.exports = { startService };
