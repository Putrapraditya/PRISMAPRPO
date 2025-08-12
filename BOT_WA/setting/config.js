const config = {
    sqlLogin: {
        User: 'sa',
        Password: 'pass@word1',
        host: '10.10.0.223',
        dialect: 'mssql',
        table: "ERAPRPO"
    }, 
    pendingMsg: {
        get: '0',
        set: '1'
    }
}

module.exports = config;