
// Toggle mobile menu
document.getElementById('mobileMenuButton').addEventListener('click', function () {
    document.getElementById('sidebar').classList.toggle('open');
});

// Toggle submenus
document.querySelectorAll('.menu-item > button').forEach(button => {
    button.addEventListener('click', function () {
        const menuItem = this.parentElement;
        const submenu = this.nextElementSibling;
        const chevron = this.querySelector('.chevron');

        menuItem.classList.toggle('active');
        chevron.classList.toggle('rotate-chevron');
    });
});

// Close mobile menu when clicking outside
document.addEventListener('click', function (event) {
    const sidebar = document.getElementById('sidebar');
    const mobileMenuButton = document.getElementById('mobileMenuButton');

    if (!sidebar.contains(event.target) && event.target !== mobileMenuButton) {
        sidebar.classList.remove('open');
    }
});