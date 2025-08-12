// Definisikan hanya sekali dengan IIFE
(function (window) {
    'use strict';

    const BadgeHelper = {
        // Mapping status ke category
        statusToCategory: {
            'ACTIVE': 'success',
            'NEW': 'primary',
            'FAILED': 'danger',
            'ERROR': 'danger',
            'PENDING': 'warning',
            'ARCHIVED': 'secondary'
        },

        // Mapping category ke CSS class
        categoryToClass: {
            'success': 'bg-green-100 text-green-800',
            'primary': 'bg-blue-100 text-blue-800',
            'danger': 'bg-red-100 text-red-800',
            'warning': 'bg-yellow-100 text-yellow-800',
            'secondary': 'bg-gray-100 text-gray-800'
        },

        getBadgeClass: function (value) {
            if (!value) return 'bg-gray-200 text-gray-800';

            const upperValue = value.toString().toUpperCase();
            const category = this.statusToCategory[upperValue] || 'default';
            return this.categoryToClass[category] || 'bg-gray-200 text-gray-800';
        },

        renderBadge: function (value) {
            const badgeClass = this.getBadgeClass(value);
            const displayText = value || '';
            return `<div class="flex space-x-2"><span class="${badgeClass} inline-block whitespace-normal break-words text-center
                  text-sm font-semibold px-3 py-1 rounded-xl min-w-[120px]">${displayText}</span></div>`;
        }
    };

    // Expose ke global window object
    window.BadgeHelper = BadgeHelper;

})(window);