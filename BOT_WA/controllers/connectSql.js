// connectSql.js
const fs = require('fs');
const path = require('path');
const { Sequelize } = require('sequelize');
const WriteToFile = require('./logs');
const configPath = path.join(process.cwd(), 'setting.json');
const config = JSON.parse(fs.readFileSync(configPath, 'utf8'));

const sequelize = new Sequelize(
  config.sqlLogin.table,
  config.sqlLogin.User,
  config.sqlLogin.Password,
  {
    host: config.sqlLogin.host,
    dialect: config.sqlLogin.dialect,
    logging: false,
  }
);

async function connectWithRetry() {
  try {
    await sequelize.authenticate();
    console.log('Connected to database successfully!');
  } catch (err) {
    console.error('Unable to connect to the database:', err.message);
    WriteToFile('Unable to connect to the database:', err.message);
    console.log('Retrying connection in 5 seconds...');
    setTimeout(connectWithRetry, 5000);
  }
}

connectWithRetry();

module.exports = sequelize;
