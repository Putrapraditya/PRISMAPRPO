var Service = require('node-windows').Service;
const path = require('path');
const WriteToFile = require('./controllers/logs');

// Create a new service object
var svc = new Service({
  name: 'ADVBotWhatsapp',
  description: 'BOT WHATSAPP untuk kirim msg internal',
  script: path.join(__dirname, 'app.js'),
  workingDirectory: __dirname,
  allowServiceLogon: true
});

// Listen for the "install" event, which indicates the
// process is available as a service.
svc.on('install', function () {
  WriteToFile('Service installed.');
  // svc.start();
});

svc.on('uninstall', function () {
  WriteToFile('Service uninstalled.');
});

svc.on('start', function () {
  WriteToFile('Service Started');
});

svc.on('stop', function () {
  WriteToFile('Service Stopped');
});

svc.on('error', function (err) {
  WriteToFile('Service error: ' + err);
});

// Parse prompt
var args = process.argv.slice(2)[0];
var s = '';
switch(args) {
  case '-i':
    svc.install();
    s += 'Service Installed';
    break;
  case '-u':
    svc.uninstall();
    s += 'Service Uninstalled';
    break;
  case '-start':
    svc.start();
    s += 'Service Started';
    break;
  case '-stop':
    svc.stop();
    s += 'Service Stopped';
    break;
  default:
    s += '-h       Help\n';
    s += '-i       Install   service\n';
    s += '-u       Uninstall service\n';
    s += '-start   Start     service\n';
    s += '-stop    Stop      service\n';
    break;
}
console.log(s);
