const express = require('express');
const http = require('http');
const { WebSocketServer } = require('ws');
const cors = require('cors');
const fs = require('fs');
const path = require('path');
const config = require(path.join(process.cwd(), 'setting.json'));
const SEQUELIZE = require('./controllers/connectSql');
const WriteToFile = require('./controllers/logs');

let botStatus = 'initializing';
let qrCode = '';

function setBotStatus(status) {
  botStatus = status;
  broadcast(JSON.stringify({ type: 'status', payload: status }));
}

function setQrCode(qr) {
  qrCode = qr;
  broadcast(JSON.stringify({ type: 'qr', payload: qr }));
}

let wss;

function broadcast(data) {
  if (!wss) return;
  wss.clients.forEach(client => {
    if (client.readyState === 1) { // WebSocket.OPEN
      client.send(data);
    }
  });
}

function startApiServer() {
  const app = express();
  app.use(cors());
  const server = http.createServer(app);
  wss = new WebSocketServer({ server });

  const port = config.monitoring.port || 3000;

  app.get('/api/status', (req, res) => {
    res.json({ status: botStatus });
  });

  app.get('/api/qr', (req, res) => {
    res.json({ qr: qrCode });
  });

  app.get('/api/logs', (req, res) => {
    const logPath = path.join(process.cwd(), 'logs.log');
    if (fs.existsSync(logPath)) {
      const logs = fs.readFileSync(logPath, 'utf8');
      res.header('Content-Type', 'text/plain');
      res.send(logs);
    } else {
      res.status(404).send('Log file not found.');
    }
  });

  wss.on('connection', async ws => {
    console.log('🔌 New client connected');
    ws.send(JSON.stringify({ type: 'status', payload: botStatus }));
    if (qrCode) {
      ws.send(JSON.stringify({ type: 'qr', payload: qrCode }));
    }

    // Send the initial message list to the newly connected client
    try {
        const s = `SELECT TOP 20 Id, IdClient, Pesan, bSend, ErrorMsg, TimeSend FROM ${config.sqlLogin.table}..Trx_SendMessage ORDER BY Id DESC`;
        const [messages] = await SEQUELIZE.query(s);
        ws.send(JSON.stringify({ type: 'messages', payload: messages }));
    } catch (error) {
        WriteToFile('Error sending initial messages to new client: ' + (error.stack || error.message));
    }
  });

  server.listen(port, () => {
    console.log(`🚀 API and WebSocket server running on http://localhost:${port}`);
  });

  return { wss, setBotStatus, setQrCode, broadcast };
}

module.exports = { startApiServer };
