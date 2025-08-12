const fs = require('fs');
const date = require('date-and-time');

function WriteToFile(msg) {
    var Path = './Logs';
    if (!fs.existsSync(Path)) {
        fs.mkdirSync(Path);
    }
    var filePath = Path + "/LOG_" + date.format(new Date(), 'YYYYMMDD') + ".txt";
    if (!fs.existsSync(filePath)) {
        let s = '';
        s += '\n----------------------------------------------------------------------';
        s += '\n                      BOT WA Baru untuk internal                      ';
        s += '\n                      ' + date.format(new Date(), 'ddd') + ", " + date.format(new Date(), 'DD-MM-YYYY');
        s += '\n----------------------------------------------------------------------';
        s += '\n[' + date.format(new Date(), 'H:mm:ss') + '] ' + msg;
        fs.writeFileSync(filePath, s);
    } else {
        let s = '';
        s += '\n[' + date.format(new Date(), 'H:mm:ss') + '] ' + msg;
        fs.appendFileSync(filePath, s);
    }
}

module.exports = WriteToFile;