const { Client, LocalAuth, MessageMedia } = require('whatsapp-web.js');
const qrcode = require('qrcode-terminal');
const path = require('path');
const fs = require('fs');
const WriteToFile = require('../controllers/logs');
const SEQUELIZE = require('../controllers/connectSql');
const config = require(path.join(process.cwd(), 'setting.json'));

const mentionRegex = /@(\d{9,16})/g;

const chromePath = path.join(process.cwd(), 'chrome-win', 'chrome.exe');

const client = new Client({
  authStrategy: new LocalAuth({ dataPath: './session' }),
  puppeteer: {
    executablePath: chromePath,
    headless: true,
    args: ['--no-sandbox', '--disable-setuid-sandbox']
  }
});

async function updateMsg(id, status, err) {
  const s = `
    UPDATE ${config.sqlLogin.table}..Trx_SendMessage
    SET bSend=${status}, ErrorMsg='${err.toString().replace(/'/g, '')}', TimeSend=GETDATE()
    WHERE Id=${id}
  `;
  await SEQUELIZE.query(s);
}

async function cekPendingMsg() {
  try {
    const s = `SELECT * FROM ${config.sqlLogin.table}..Trx_SendMessage WHERE bSend = ${config.pendingMsg.get}`;
    return await SEQUELIZE.query(s);
  } catch (error) {
    WriteToFile('Error cekPendingMsg: ' + (error.stack || error.message));
    return [[]];
  }
}

async function saveReceivedMsg(IdClient, IdRoom, msg) {
  const s = `EXEC ${config.sqlLogin.table}.dbo.saveReceivedmsg :IdClient, :IdRoom, :msg`;
  return await SEQUELIZE.query(s, {
    replacements: { IdClient, IdRoom, msg }
  });
}

async function getAndBroadcastMessages(broadcast) {
  try {
    const s = `SELECT TOP 20 Id, IdClient, Pesan, bSend, ErrorMsg, TimeSend FROM ${config.sqlLogin.table}..Trx_SendMessage ORDER BY Id DESC`;
    const [messages] = await SEQUELIZE.query(s);
    broadcast(JSON.stringify({ type: 'messages', payload: messages }));
  } catch (error) {
    const errorMessage = 'Error getting and broadcasting messages: ' + (error.stack || error.message);
    WriteToFile(errorMessage);
    // Optionally broadcast an error to the client
    broadcast(JSON.stringify({ type: 'error', payload: 'Could not fetch message logs.' }));
  }
}

async function sendPendingMsg(rows) {
  for (const row of rows) {
    let number = row.IdClient.includes('@') ? row.IdClient : `${row.IdClient}@c.us`;

    try {
      const chat = await client.getChatById(number);
      let pesan = row.Pesan || '';
      const attachmentPath = row.Attachment || '';
      const rawMentions = row.Mentions || '';

      const mentionNumbersInText = [...pesan.matchAll(mentionRegex)].map(m => m[1]);
      const rawMentionIds = rawMentions.split(';').map(x => x.trim()).filter(x => x.endsWith('@c.us'));

      const filteredMentionIds = rawMentionIds.filter(id => {
        const phone = id.split('@')[0];
        return mentionNumbersInText.includes(phone);
      });

      let options = {};
      if (filteredMentionIds.length > 0) {
        const mentionContacts = await Promise.all(
          filteredMentionIds.map(id => client.getContactById(id))
        );
        options.mentions = mentionContacts;
      }

      if (attachmentPath && fs.existsSync(attachmentPath)) {
        const media = MessageMedia.fromFilePath(attachmentPath);
        options.caption = pesan;
        await client.sendMessage(chat.id._serialized, media, options);
        console.log('✅ File terkirim ke', number);
      } else {
        if (!pesan.trim()) {
          pesan = '[Pesan kosong]';
        }
        await client.sendMessage(chat.id._serialized, pesan, options);
        console.log('✅ Pesan terkirim ke', number);
      }

      await updateMsg(row.Id, config.pendingMsg.set, '');
    } catch (error) {
      WriteToFile('Error kirim pesan: ' + (error.stack || error.message));
      await updateMsg(row.Id, -1, error.message || error.toString());
    }
  }
}

function startService({ setBotStatus, setQrCode, broadcast }) {
  client.on('qr', qr => {
    console.log('🔐 Scan QR ini:');
    qrcode.generate(qr, { small: true });
    setQrCode(qr);
    setBotStatus('QR Code generated. Waiting for scan.');
  });

  client.on('auth_failure', (msg) => {
    const errorMessage = `Authentication failure: ${msg}`;
    setBotStatus(errorMessage);
    WriteToFile(errorMessage);
    broadcast(JSON.stringify({ type: 'error', payload: errorMessage }));
  });

  client.on('ready', () => {
    console.log('✅ WhatsApp Client siap');
    setQrCode(''); // Clear QR code on successful login
    setBotStatus('Connected');

    // Initial fetch
    getAndBroadcastMessages(broadcast);

    setInterval(async () => {
      const res = await cekPendingMsg();
      if (res[0].length > 0) {
        await sendPendingMsg(res[0]);
      }
      // Always broadcast after the interval
      await getAndBroadcastMessages(broadcast);
    }, 5000);
  });

  client.on('message', async msg => {
    try {
      const chat = await msg.getChat();
      const res = await saveReceivedMsg(msg.id.remote, chat.id._serialized, msg.body);
      if (res[0].length > 0) await sendPendingMsg(res[0]);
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
