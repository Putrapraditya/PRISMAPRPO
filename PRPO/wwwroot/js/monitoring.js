function initializeMonitoring(wsUrl) {
    const statusEl = document.getElementById('bot-status');
    const qrContainer = document.getElementById('qr-code-container');
    const logBody = document.getElementById('message-log-body');
    let qrCodeInstance = null;

    function connect() {
        const ws = new WebSocket(wsUrl);

        ws.onopen = () => {
            console.log('WebSocket connection established');
            updateStatus('Connecting to Bot...', 'bg-warning');
        };

        ws.onmessage = (event) => {
            try {
                const data = JSON.parse(event.data);
                switch (data.type) {
                    case 'status':
                        handleStatusUpdate(data.payload);
                        break;
                    case 'qr':
                        handleQrCode(data.payload);
                        break;
                    case 'messages':
                        handleMessageLog(data.payload);
                        break;
                    case 'error':
                        console.error('Received error from server:', data.payload);
                        break;
                }
            } catch (error) {
                console.error('Error processing message:', error);
            }
        };

        ws.onclose = () => {
            console.log('WebSocket connection closed. Reconnecting in 5 seconds...');
            updateStatus('Disconnected', 'bg-danger');
            setTimeout(connect, 5000);
        };

        ws.onerror = (error) => {
            console.error('WebSocket error:', error);
            updateStatus('Connection Error', 'bg-danger');
            ws.close();
        };
    }

    function handleStatusUpdate(status) {
        if (status.toLowerCase().includes('connected')) {
            updateStatus(status, 'bg-success');
        } else if (status.toLowerCase().includes('error') || status.toLowerCase().includes('failure')) {
            updateStatus(status, 'bg-danger');
        } else {
            updateStatus(status, 'bg-info');
        }
    }

    function handleQrCode(qrString) {
        qrContainer.innerHTML = '';
        if (qrString) {
            if (!qrCodeInstance) {
                 qrCodeInstance = new QRCode(qrContainer, {
                    text: qrString,
                    width: 256,
                    height: 256,
                    colorDark: "#000000",
                    colorLight: "#ffffff",
                    correctLevel: QRCode.CorrectLevel.H
                });
            } else {
                qrCodeInstance.clear();
                qrCodeInstance.makeCode(qrString);
            }
        } else {
            qrContainer.innerHTML = '<p class="text-success">Client is authenticated and ready.</p>';
        }
    }

    function handleMessageLog(messages) {
        logBody.innerHTML = ''; // Clear existing logs
        if (!messages || messages.length === 0) {
            logBody.innerHTML = '<tr><td colspan="6" class="text-center">No messages found.</td></tr>';
            return;
        }

        messages.forEach(msg => {
            const row = document.createElement('tr');
            let statusClass = '';
            let statusText = '';

            switch (msg.bSend) {
                case 1:
                    statusText = 'Sent';
                    statusClass = 'status-sent';
                    break;
                case -1:
                    statusText = 'Error';
                    statusClass = 'status-error';
                    break;
                default:
                    statusText = 'Pending';
                    statusClass = 'status-pending';
                    break;
            }

            row.innerHTML = `
                <td>${msg.Id}</td>
                <td>${msg.IdClient || ''}</td>
                <td>${msg.Pesan || ''}</td>
                <td><span class="${statusClass}">${statusText}</span></td>
                <td>${msg.ErrorMsg || ''}</td>
                <td>${msg.TimeSend ? new Date(msg.TimeSend).toLocaleString() : ''}</td>
            `;
            logBody.appendChild(row);
        });
    }

    function updateStatus(text, badgeClass) {
        statusEl.textContent = text;
        statusEl.className = `badge ${badgeClass}`;
    }

    // Initial connection
    connect();
}
