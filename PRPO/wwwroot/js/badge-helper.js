(function (window) {
    'use strict';

    const BadgeHelper = {
        // Mapping status DB ke kategori warna
        statusToCategory: {
            'APPR': 'success',     // Approve
            'CMPL': 'success',     // Approve
            'VERIF': 'success',     // Verified
            'NEW': 'primary',     // New
            'SMBT': 'warning',     // Submited
            'VFER': 'warning',     // Need Verified
            'DECL': 'danger',    // Deleted
            'NAPD': 'warning', 
            'NAPPR': 'warning', 
            'DEL': 'secondary', 
        },

        // Mapping status DB ke display text
        statusToDisplayText: {
            'APPR': 'Approve',
            'VERIF': 'Verified',
            'NEW': 'New',
            'SMBT': 'Submited',
            'VFER': 'Need Verified',
            'DECL': 'Decline',
            'NAPD': 'Need Approve Director', 
            'CMPL': 'Completed',
            'NAPPR': 'Need Approve',
            'DEL': 'Delete',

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

            const category = this.statusToCategory[value] || 'default';
            return this.categoryToClass[category] || 'bg-gray-200 text-gray-800';
        },

        renderBadge: function (value) {
            const badgeClass = this.getBadgeClass(value);
            const displayText = this.statusToDisplayText[value] || value || '';
            return `<div class="flex space-x-2"><span class="${badgeClass} inline-block whitespace-normal break-words text-center
                  text-sm font-semibold px-3 py-1 rounded-xl">${displayText}</span></div>`;
        }
    };

    // Expose ke global window object
    window.BadgeHelper = BadgeHelper;

})(window);
