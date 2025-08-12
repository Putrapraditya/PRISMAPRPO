const nodemailer = require('nodemailer');
const WriteToFile = require('../controllers/logs');
const SEQUELIZE = require('../controllers/connectSql');
const path = require('path');
const fs = require('fs');
const axios = require('axios');
const os = require('os');

// Load setting.json
const config = require(path.join(process.cwd(), 'setting.json'));
const emailConfig = config.emailSmtp;
const tableName = config.sqlLogin.table;

// Konfigurasi transporter SMTP
const transporter = nodemailer.createTransport({
  host: emailConfig.host,
  port: emailConfig.port,
  secure: false,
  auth: {
    user: emailConfig.username,
    pass: emailConfig.password
  }
});

// Ambil attachment berdasarkan EmailId
async function getAttachments(emailId) {
  try {
    const sql = `SELECT * FROM ${tableName}..Trx_NotificationEmailAttachment WHERE EmailId = ${emailId}`;
    const [rows] = await SEQUELIZE.query(sql);

    const attachments = [];
    for (const row of rows) {
      const fileName = row.FileName;
      const url = row.FileUrl;

      if (url.startsWith('http://') || url.startsWith('https://')) {
        try {
          const response = await axios.get(url, { responseType: 'arraybuffer' });
          const tempFilePath = path.join(os.tmpdir(), fileName);
          fs.writeFileSync(tempFilePath, response.data);
          attachments.push({ filename: fileName, path: tempFilePath });
        } catch (err) {
          WriteToFile(`Gagal download attachment dari URL: ${url} - ${err.message}`);
        }
      } else if (fs.existsSync(url)) {
        attachments.push({ filename: fileName, path: url });
      } else {
        WriteToFile(`Attachment tidak ditemukan di path: ${url}`);
      }
    }

    return attachments;
  } catch (error) {
    WriteToFile('Error getAttachments: ' + error.message);
    return [];
  }
}

// Kirim email dengan lampiran jika ada
async function sendEmail(to, subject, html, emailId) {
  const attachments = await getAttachments(emailId);

  const mailOptions = {
    from: `"${emailConfig.displayName}" <${emailConfig.username}>`,
    to,
    subject,
    html,
    attachments
  };

  return transporter.sendMail(mailOptions);
}

// Ambil email yang belum dikirim
async function getPendingEmails() {
  try {
    const sql = `SELECT * FROM ${tableName}..trx_NotificationEmail WHERE Bsend = ${config.pendingEmail.get}`;
    return await SEQUELIZE.query(sql);
  } catch (error) {
    WriteToFile('Error getPendingEmails: ' + error.message);
    return [[]];
  }
}

// Update status email
async function updateEmailStatus(id, status, errorMsg) {
  const s = `
    UPDATE ${tableName}..trx_NotificationEmail
    SET Bsend=${status},
        ErrorMsg='${(errorMsg || '').replace(/'/g, '')}',
        TimeSend=GETDATE()
    WHERE Id=${id};
  `;
  await SEQUELIZE.query(s);
}

// Proses semua email yang belum dikirim
async function processEmails() {
  const [rows] = await getPendingEmails();

  for (const row of rows) {
    try {
      const isi = row.Massage || '[Tanpa Isi]';
      await sendEmail(row.Email, row.Subject, isi, row.Id);
      console.log(`📧 Email sent to: ${row.Email}`);
      WriteToFile(`Email sent to ${row.Email}`);
      await updateEmailStatus(row.Id, config.pendingEmail.set, '');
    } catch (err) {
      console.error('❌ Error sending email:', err.message);
      WriteToFile('Error sending email to ' + row.Email + ': ' + err.message);
      await updateEmailStatus(row.Id, -1, err.message);
    }
  }
}

// Mulai email service (looping tiap 10 detik)
function startEmailService() {
  console.log('📨 Email service started...');
  setInterval(() => {
    processEmails();
  }, 10000);
}

module.exports = { startEmailService };
