// Gulp and package
const {src, dest, parallel, series, watch} = require('gulp');

// Plugins
const autoprefixer = require('autoprefixer');
const concat = require('gulp-concat');
const cssnano = require('cssnano');
const pixrem = require('postcss-pixrem');
const plumber = require('gulp-plumber');
const postcss = require('gulp-postcss');
const rename = require('gulp-rename');
const npmdist = require('gulp-npm-dist');
const replace = require('gulp-replace');
const gulUglifyES = require('gulp-uglify-es');
const gulpSass = require('gulp-sass');
const dartSass = require('sass');
const tildeImporter = require('node-sass-tilde-importer');
const sass = gulpSass(dartSass);
const uglify = gulUglifyES.default;
const pluginFile = require("./plugins.config"); // Import the plugins list


const paths = {
    baseDistAssets: "wwwroot/",  // build assets directory
    baseSrcAssets: "wwwroot/",   // source assets directory
};
// Copying Third Party Plugins Assets
const plugins = function () {
    const out = paths.baseDistAssets + "/plugins/";

    pluginFile.forEach(({name, vendorsJS, vendorCSS, vendorFonts, assets, fonts, font, media, img, webfonts}) => {

        const handleError = (label, files) => (err) => {
            const shortMsg = err.message.split('\n')[0];
            console.error(`\n${label} - ${shortMsg}`);
            throw new Error(`${label} failed`);
        };

        if (vendorsJS) {
            src(vendorsJS)
                .on('error', handleError('vendorsJS'))
                .pipe(concat("vendors.min.js"))
                .pipe(dest(paths.baseDistAssets + "/js/"));
        }

        if (vendorCSS) {
            src(vendorCSS)
              .pipe(concat("vendors.min.css"))
              .on('error', handleError('vendorCSS'))
              .pipe(replace(/url\((['"]?)(remixicon|boxicons)/g, "url($1fonts/$2"))
              .pipe(dest(paths.baseDistAssets + "/css/"));
        }

        if (vendorFonts) {
            src(vendorFonts)
                .on('error', handleError('vendorFonts'))
                .pipe(dest(paths.baseDistAssets + "/css/fonts/"));
        }

        if (assets) {
            src(assets)
                .on('error', handleError('assets'))
                .pipe(dest(`${out}${name}/`));
        }

        if (img) {
            src(img)
                .on('error', handleError('img'))
                .pipe(dest(`${out}${name}/images/`));
        }

        if (media) {
            src(media)
                .on('error', handleError('media'))
                .pipe(dest(`${out}${name}/`));
        }


        if (fonts) {
            src(fonts)
                .on('error', handleError('fonts'))
                .pipe(dest(`${out}${name}/fonts/`));
        }

        if (font) {
            src(font)
                .on('error', handleError('font'))
                .pipe(dest(`${out}${name}/font/`));
        }

        if (webfonts) {
            src(webfonts)
                .on('error', handleError('webfonts'))
                .pipe(dest(`${out}${name}/webfonts/`));
        }
    });

    return Promise.resolve();
};

const processCss = [
    autoprefixer(), // adds vendor prefixes
    pixrem(), // add fallbacks for rem units
];

const minifyCss = [
    cssnano({preset: 'default'}), // minify result
];

const styles = function () {
    const out = paths.baseDistAssets + "/css/";

    return src(paths.baseSrcAssets + "/scss/**/*.scss")
        .pipe(
            sass({
                importer: tildeImporter,
                includePaths: [paths.baseSrcAssets + "/scss"],
            }).on('error', sass.logError),
        )
        .pipe(plumber()) // Checks for errors
        .pipe(postcss(processCss))
        .pipe(dest(out))
        .pipe(rename({suffix: '.min'}))
        .pipe(postcss(minifyCss)) // Minifies the result
        .pipe(dest(out));
};

// Pages-level scripts that ship with the Inspinia template and are referenced
// directly from Razor Pages (e.g. `/js/pages/auth-password.js` from
// ResetPassword.cshtml). The template lives outside the Web project, so the
// Gulp pipeline materialises the asset into `wwwroot/js/pages/` during build.
// `allowEmpty` keeps the build green when running from a checkout that does
// not include `InspinaTemplate/` (CI artifacts, slim clones).
const inspiniaPages = function () {
    const out = paths.baseDistAssets + "/js/pages/";
    const inspiniaPagesSource = [
        "../../InspinaTemplate/Inspinia/wwwroot/js/pages/auth-password.js",
    ];

    return src(inspiniaPagesSource, {allowEmpty: true})
        .on('error', (err) => {
            const shortMsg = err.message.split('\n')[0];
            console.error(`\ninspiniaPages - ${shortMsg}`);
            throw new Error('inspiniaPages failed');
        })
        .pipe(dest(out));
};

function watchFiles() {
    watch(paths.baseSrcAssets + "/scss/**/*.scss", series(styles));
}


// Production Tasks
exports.default = series(
    plugins,
    parallel(styles),
    parallel(inspiniaPages),
    parallel(watchFiles)
);

// Build Tasks
exports.build = series(
    plugins,
    parallel(styles),
    parallel(inspiniaPages),
);
