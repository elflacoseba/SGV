module.exports = [
    {
        vendorsJS: [
            "./node_modules/bootstrap/dist/js/bootstrap.bundle.min.js",
            "./node_modules/simplebar/dist/simplebar.min.js",
            "./node_modules/flatpickr/dist/flatpickr.min.js",
            "./node_modules/choices.js/public/assets/scripts/choices.min.js",
            "./node_modules/prismjs/prism.js",
            "./node_modules/prismjs/plugins/normalize-whitespace/prism-normalize-whitespace.min.js",
        ],
        vendorCSS: ["./node_modules/flatpickr/dist/flatpickr.min.css", "./node_modules/choices.js/public/assets/styles/choices.min.css", "./node_modules/@tabler/icons-webfont/dist/tabler-icons.min.css"],
        vendorFonts: [
            "./node_modules/@tabler/icons-webfont/dist/fonts/tabler-icons.woff2",
            "./node_modules/@tabler/icons-webfont/dist/fonts/tabler-icons.woff",
            "./node_modules/@tabler/icons-webfont/dist/fonts/tabler-icons.ttf",
            // Subconjuntos woff2 referenciados por los @font-face de tabler-icons.min.css
            // (uno por categoría). Sin estos archivos los iconos de fuente no se renderizan.
            "./node_modules/@tabler/icons-webfont/dist/fonts/tabler-icons.*.woff2",
            "!./node_modules/@tabler/icons-webfont/dist/fonts/tabler-icons-200.*.woff2",
            "!./node_modules/@tabler/icons-webfont/dist/fonts/tabler-icons-300.*.woff2",
            "!./node_modules/@tabler/icons-webfont/dist/fonts/tabler-icons-filled.*.woff2",
        ],
    },
    {
        name: "choices",
        assets: ["./node_modules/choices.js/public/assets/scripts/choices.min.js", "./node_modules/choices.js/public/assets/styles/choices.min.css"],
    },
    {
        name: "echarts",
        assets: ["./node_modules/echarts/dist/echarts.min.js"],
    },
    {
        name: "sweetalert2",
        assets: [
            "./node_modules/sweetalert2/dist/sweetalert2.all.min.js",
            "./node_modules/sweetalert2/dist/sweetalert2.min.css"
        ],
    },
]
