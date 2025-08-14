const { startService } = require('./services/whatsappSender');
const { startEmailService } = require('./services/emailSender');
const { startApiServer } = require('./api');
const WriteToFile = require('./controllers/logs');

const { wss, setBotStatus, setQrCode, broadcast } = startApiServer();

process.on('uncaughtException', (err, origin) => {
  const errorMessage = `Caught exception: ${err}\n` + `Exception origin: ${origin}`;
  console.error(errorMessage);
  WriteToFile(errorMessage);
  setBotStatus(`Error: ${err.message}`);
  broadcast(JSON.stringify({ type: 'error', payload: `Error: ${err.message}` }));
});

process.on('unhandledRejection', (reason, promise) => {
  const errorMessage = 'Unhandled Rejection at: ' + promise + ' reason: ' + reason;
  console.error(errorMessage);
  WriteToFile(errorMessage);
  setBotStatus(`Error: Unhandled Rejection`);
  broadcast(JSON.stringify({ type: 'error', payload: 'Error: Unhandled Rejection' }));
});

// Mulai WhatsApp bot
startService({ setBotStatus, setQrCode, broadcast });

// Mulai email service
// startEmailService();
