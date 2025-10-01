/**
 * A collection of shared helper functions for the PRPO application.
 */
const AppHelpers = {
    /**
     * A generic function to confirm an action with the user and then execute a fetch request.
     * @param {object} options The options for the confirmation and fetch request.
     * @param {string} options.url The URL to send the request to.
     * @param {string} [options.method='PUT'] The HTTP method to use.
     * @param {string} options.title The title for the confirmation dialog.
     * @param {string} options.text The text for the confirmation dialog.
     * @param {string} [options.confirmButtonText='Yes, do it!'] The text for the confirm button.
     * @param {function} options.onSuccess A callback function to execute on success.
     */
    confirmAction: function (options) {
        const {
            url,
            method = 'PUT',
            title,
            text,
            confirmButtonText = 'Yes, do it!',
            onSuccess
        } = options;

        const csrfToken = document.querySelector('input[name="__RequestVerificationToken"]')?.value;

        if (!csrfToken) {
            showToast('CSRF token not found. Please refresh the page.', 'error');
            return;
        }

        Swal.fire({
            title: title,
            text: text,
            icon: 'warning',
            showCancelButton: true,
            confirmButtonText: confirmButtonText,
            cancelButtonText: 'Cancel',
            reverseButtons: true
        }).then((result) => {
            if (result.isConfirmed) {
                Swal.fire({
                    title: 'Processing...',
                    text: 'Please wait',
                    allowOutsideClick: false,
                    didOpen: () => {
                        Swal.showLoading();
                    }
                });

                fetch(url, {
                    method: method,
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': csrfToken
                    }
                })
                    .then(response => {
                        if (!response.ok) {
                            return response.json().then(err => {
                                throw new Error(err.message || 'Server error');
                            });
                        }
                        return response.json();
                    })
                    .then(data => {
                        Swal.close();
                        if (data.success) {
                            showToast(data.message || 'Operation successful!', 'success');
                            if (onSuccess && typeof onSuccess === 'function') {
                                onSuccess(data);
                            }
                        } else {
                            const icon = data.type || 'error';
                            Swal.fire('Info', data.message, icon);
                        }
                    })
                    .catch(error => {
                        Swal.close();
                        console.error('Fetch error:', error);
                        showToast(error.message || 'Failed to connect to the server.', 'error');
                    });
            }
        });
    },

    /**
     * A wrapper for the fetch API to simplify making AJAX calls.
     * @param {string} url The URL to fetch.
     * @param {object} options The options for the fetch request.
     * @returns {Promise<any>} A promise that resolves with the JSON data.
     */
    fetchData: async function (url, options = {}) {
        const csrfToken = document.querySelector('input[name="__RequestVerificationToken"]')?.value;

        const defaultHeaders = {
            'Content-Type': 'application/json',
            'RequestVerificationToken': csrfToken
        };

        const config = {
            ...options,
            headers: { ...defaultHeaders, ...options.headers }
        };

        try {
            const response = await fetch(url, config);

            if (!response.ok) {
                const errorText = await response.text();
                throw new Error(`HTTP error! status: ${response.status}, response: ${errorText}`);
            }

            return await response.json();
        } catch (error) {
            console.error('Fetch data error:', error);
            showToast('An error occurred while fetching data.', 'error');
            throw error;
        }
    }
};
