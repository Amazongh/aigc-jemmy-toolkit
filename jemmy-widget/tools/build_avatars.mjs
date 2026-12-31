/**
 * Build high-craft cel-shaded chibi Gemini-chan ("Jemmy / 捷咪") 3-state transparent PNGs
 * and Windows .ico tray icon using SVG + local Edge headless transparent rasterizer.
 */
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, unlinkSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const __dirname = dirname(fileURLToPath(import.meta.url));
const projectRoot = join(__dirname, '..');
const avatarDir = join(projectRoot, 'assets', 'avatars');
const tmpDir = join(__dirname, '.svg_tmp');
mkdirSync(avatarDir, { recursive: true });
mkdirSync(tmpDir, { recursive: true });

function findEdge() {
  const candidates = [
    'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
    'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
    'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
  ];
  for (const c of candidates) {
    if (existsSync(c)) return c;
  }
  throw new Error('Could not locate msedge.exe or chrome.exe');
}

function fourPointStar(cx, cy, rOuter, rInner, fill, stroke = '#1E2542', sw = 2.4) {
  const pts = [];
  for (let i = 0; i < 8; i++) {
    const r = i % 2 === 0 ? rOuter : rInner;
    const a = (i * Math.PI) / 4 - Math.PI / 2;
    pts.push(`${(cx + r * Math.cos(a)).toFixed(1)},${(cy + r * Math.sin(a)).toFixed(1)}`);
  }
  return `<polygon points="${pts.join(' ')}" fill="${fill}" stroke="${stroke}" stroke-width="${sw}" stroke-linejoin="round"/>`;
}

function buildSvg(mode) {
  // mode: 'idle' | 'working' | 'happy'
  const isWorking = mode === 'working';
  const isHappy = mode === 'happy';

  // Common defs (cel-shaded anime gradients & crisp shadows)
  const defs = `
  <defs>
    <!-- Hair icy pearl-sky to soft periwinkle lavender -->
    <linearGradient id="hairMain" x1="0" y1="0" x2="0.15" y2="1">
      <stop offset="0%" stop-color="#E6F2FF"/>
      <stop offset="42%" stop-color="#B9D9FF"/>
      <stop offset="82%" stop-color="#8EB4FA"/>
      <stop offset="100%" stop-color="#8B8DF7"/>
    </linearGradient>
    <linearGradient id="hairBack" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0%" stop-color="#9AC0FA"/>
      <stop offset="65%" stop-color="#7594EB"/>
      <stop offset="100%" stop-color="#5E73D4"/>
    </linearGradient>
    <linearGradient id="hairShadow" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0%" stop-color="#7B9CEB" stop-opacity="0.55"/>
      <stop offset="100%" stop-color="#5B6CD1" stop-opacity="0.72"/>
    </linearGradient>
    <linearGradient id="hairShine" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0%" stop-color="#FFFFFF" stop-opacity="0"/>
      <stop offset="28%" stop-color="#FFFFFF" stop-opacity="0.88"/>
      <stop offset="50%" stop-color="#E0F7FF" stop-opacity="0.95"/>
      <stop offset="72%" stop-color="#FFFFFF" stop-opacity="0.85"/>
      <stop offset="100%" stop-color="#FFFFFF" stop-opacity="0"/>
    </linearGradient>

    <!-- Skin warm anime peach -->
    <linearGradient id="skinGrad" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0%" stop-color="#FFF2EC"/>
      <stop offset="72%" stop-color="#FFE6DB"/>
      <stop offset="100%" stop-color="#FFD4C5"/>
    </linearGradient>
    <radialGradient id="blushGrad" cx="50%" cy="50%" r="50%">
      <stop offset="0%" stop-color="#FF7AA2" stop-opacity="${isHappy ? '0.78' : '0.52'}"/>
      <stop offset="65%" stop-color="#FF99B8" stop-opacity="${isHappy ? '0.36' : '0.20'}"/>
      <stop offset="100%" stop-color="#FF99B8" stop-opacity="0"/>
    </radialGradient>

    <!-- Jewel sapphire-violet-aqua anime iris -->
    <linearGradient id="irisGrad" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0%" stop-color="#1A255C"/>
      <stop offset="32%" stop-color="#3552C9"/>
      <stop offset="68%" stop-color="#5894FA"/>
      <stop offset="92%" stop-color="#7BE3FF"/>
      <stop offset="100%" stop-color="#D8B4FE"/>
    </linearGradient>

    <!-- Outfit navy & cobalt tech hoodie -->
    <linearGradient id="jacketGrad" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0%" stop-color="#2D3C75"/>
      <stop offset="55%" stop-color="#1E2954"/>
      <stop offset="100%" stop-color="#172042"/>
    </linearGradient>
    <linearGradient id="collarGrad" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0%" stop-color="#FFFFFF"/>
      <stop offset="100%" stop-color="#DBEAFE"/>
    </linearGradient>
    <linearGradient id="bowGrad" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0%" stop-color="#60A5FA"/>
      <stop offset="55%" stop-color="#4F46E5"/>
      <stop offset="100%" stop-color="#7C3AED"/>
    </linearGradient>
    <linearGradient id="skirtGrad" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0%" stop-color="#2A3973"/>
      <stop offset="100%" stop-color="#1B2552"/>
    </linearGradient>
    <linearGradient id="earInner" x1="0" y1="0" x2="0" y2="1">
      <stop offset="0%" stop-color="#A5F3FC"/>
      <stop offset="100%" stop-color="#38BDF8"/>
    </linearGradient>
    <linearGradient id="starGem" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0%" stop-color="#E0F2FE"/>
      <stop offset="45%" stop-color="#60A5FA"/>
      <stop offset="100%" stop-color="#A855F7"/>
    </linearGradient>
    <linearGradient id="holoPad" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0%" stop-color="#0EA5E9" stop-opacity="0.92"/>
      <stop offset="55%" stop-color="#2563EB" stop-opacity="0.94"/>
      <stop offset="100%" stop-color="#6366F1" stop-opacity="0.92"/>
    </linearGradient>
    <linearGradient id="haloGrad" x1="0" y1="0" x2="1" y2="0">
      <stop offset="0%" stop-color="#60A5FA"/>
      <stop offset="50%" stop-color="#A78BFA"/>
      <stop offset="100%" stop-color="#38BDF8"/>
    </linearGradient>
  </defs>`;

  // Twin-star Gemini orbital halo floating gracefully above her crown
  const backHalo = `
  <g id="gemini-halo" opacity="0.95">
    <ellipse cx="256" cy="64" rx="88" ry="15" transform="rotate(-5 256 64)"
             fill="none" stroke="#1E2542" stroke-width="6.5" opacity="0.22"/>
    <ellipse cx="256" cy="64" rx="88" ry="15" transform="rotate(-5 256 64)"
             fill="none" stroke="url(#haloGrad)" stroke-width="4.2"/>
    ${fourPointStar(170, 72, 11, 3.8, '#60A5FA', '#1E2542', 2.2)}
    ${fourPointStar(342, 56, 10, 3.5, '#C084FC', '#1E2542', 2.2)}
  </g>`;

  // Bouncy twin-tails behind head & body
  const twinTailTilt = isHappy ? -6 : (isWorking ? 3 : 0);
  const backHair = `
  <g id="back-hair">
    <!-- Left twin-tail -->
    <g transform="rotate(${twinTailTilt} 152 178)">
      <path d="M 156 168
               C 108 164, 62 204, 58 266
               C 55 314, 78 358, 114 378
               C 103 348, 108 320, 124 298
               C 118 332, 134 358, 152 368
               C 150 324, 158 276, 166 232 Z"
            fill="url(#hairMain)" stroke="#1E2542" stroke-width="5.2" stroke-linejoin="round"/>
      <!-- Left twin-tail inner shadow & strand line -->
      <path d="M 142 192 C 110 218, 92 266, 98 326 C 110 296, 122 274, 146 254 Z"
            fill="url(#hairShadow)"/>
      <path d="M 118 214 C 90 248, 82 292, 92 338" fill="none" stroke="#1E2542" stroke-width="3" stroke-linecap="round" opacity="0.55"/>
      <!-- Left specular streak -->
      <path d="M 96 226 C 84 248, 82 266, 86 284" fill="none" stroke="#FFFFFF" stroke-width="6" stroke-linecap="round" opacity="0.65"/>
      <!-- Left hair-tie scrunchie -->
      <ellipse cx="152" cy="176" rx="14" ry="18" transform="rotate(-18 152 176)"
               fill="#25346B" stroke="#1E2542" stroke-width="4.2"/>
      ${fourPointStar(150, 176, 8, 3, '#38BDF8', '#1E2542', 1.8)}
    </g>

    <!-- Right twin-tail -->
    <g transform="rotate(${-twinTailTilt} 360 178)">
      <path d="M 356 168
               C 404 164, 450 204, 454 266
               C 457 314, 434 358, 398 378
               C 409 348, 404 320, 388 298
               C 394 332, 378 358, 360 368
               C 362 324, 354 276, 346 232 Z"
            fill="url(#hairMain)" stroke="#1E2542" stroke-width="5.2" stroke-linejoin="round"/>
      <path d="M 370 192 C 402 218, 420 266, 414 326 C 402 296, 390 274, 366 254 Z"
            fill="url(#hairShadow)"/>
      <path d="M 394 214 C 422 248, 430 292, 420 338" fill="none" stroke="#1E2542" stroke-width="3" stroke-linecap="round" opacity="0.55"/>
      <path d="M 416 226 C 428 248, 430 266, 426 284" fill="none" stroke="#FFFFFF" stroke-width="6" stroke-linecap="round" opacity="0.65"/>
      <!-- Right hair-tie scrunchie -->
      <ellipse cx="360" cy="176" rx="14" ry="18" transform="rotate(18 360 176)"
               fill="#25346B" stroke="#1E2542" stroke-width="4.2"/>
      ${fourPointStar(362, 176, 8, 3, '#A78BFA', '#1E2542', 1.8)}
    </g>

    <!-- Back hair base behind neck -->
    <path d="M 164 236 C 166 296, 186 322, 256 324 C 326 322, 346 296, 348 236 Z"
          fill="url(#hairBack)" stroke="#1E2542" stroke-width="4.8"/>
  </g>`;

  // Legs & cute shoes (fixed ground baseline at y=476 across all states!)
  const legs = `
  <g id="legs">
    <!-- Left leg -->
    <path d="M 218 408 L 214 446 C 214 454, 240 454, 242 446 L 244 408 Z"
          fill="url(#skinGrad)" stroke="#1E2542" stroke-width="4.4" stroke-linejoin="round"/>
    <!-- Left navy sock -->
    <path d="M 215 424 L 214 448 L 242 448 L 243 424 Z"
          fill="#222E5E" stroke="#1E2542" stroke-width="4.2" stroke-linejoin="round"/>
    <line x1="216" y1="430" x2="242" y2="430" stroke="#38BDF8" stroke-width="2.6"/>
    <!-- Left cyber sneaker -->
    <path d="M 205 450 C 202 464, 212 474, 232 474 C 246 474, 250 466, 246 452 C 242 445, 212 444, 205 450 Z"
          fill="#FFFFFF" stroke="#1E2542" stroke-width="4.5" stroke-linejoin="round"/>
    <path d="M 208 463 C 216 468, 236 468, 246 463" fill="none" stroke="#3B82F6" stroke-width="4.2" stroke-linecap="round"/>

    <!-- Right leg -->
    <path d="M 268 408 L 270 446 C 272 454, 298 454, 298 446 L 294 408 Z"
          fill="url(#skinGrad)" stroke="#1E2542" stroke-width="4.4" stroke-linejoin="round"/>
    <!-- Right navy sock -->
    <path d="M 269 424 L 270 448 L 298 448 L 297 424 Z"
          fill="#222E5E" stroke="#1E2542" stroke-width="4.2" stroke-linejoin="round"/>
    <line x1="270" y1="430" x2="296" y2="430" stroke="#38BDF8" stroke-width="2.6"/>
    <!-- Right cyber sneaker -->
    <path d="M 266 452 C 262 466, 266 474, 280 474 C 300 474, 310 464, 307 450 C 300 444, 270 445, 266 452 Z"
          fill="#FFFFFF" stroke="#1E2542" stroke-width="4.5" stroke-linejoin="round"/>
    <path d="M 266 463 C 276 468, 296 468, 304 463" fill="none" stroke="#3B82F6" stroke-width="4.2" stroke-linecap="round"/>
  </g>`;

  // Torso, pleated skirt, sailor collar & Gemini bow
  const torso = `
  <g id="torso">
    <!-- Pleated skirt -->
    <path d="M 206 376 L 184 420 C 208 430, 304 430, 328 420 L 306 376 Z"
          fill="url(#skirtGrad)" stroke="#1E2542" stroke-width="4.8" stroke-linejoin="round"/>
    <!-- Skirt cyan trim stripe -->
    <path d="M 190 411 C 216 420, 296 420, 322 411" fill="none" stroke="#38BDF8" stroke-width="3.6" stroke-linecap="round"/>
    <!-- Skirt pleat lines -->
    <path d="M 224 384 L 214 422 M 256 385 L 256 425 M 288 384 L 298 422"
          stroke="#131A38" stroke-width="2.8" stroke-linecap="round" opacity="0.72"/>

    <!-- Cropped dark-navy tech sailor jacket -->
    <path d="M 204 316 C 194 334, 194 374, 200 388 C 224 396, 288 396, 312 388 C 318 374, 318 334, 308 316 Z"
          fill="url(#jacketGrad)" stroke="#1E2542" stroke-width="4.8" stroke-linejoin="round"/>
    <!-- Center white shirt V-panel -->
    <polygon points="234,316 256,356 278,316" fill="#FFFFFF" stroke="#1E2542" stroke-width="3.4" stroke-linejoin="round"/>
    <!-- Sailor collar flaps -->
    <path d="M 202 318 L 246 354 L 230 364 L 194 338 Z"
          fill="url(#collarGrad)" stroke="#1E2542" stroke-width="4.2" stroke-linejoin="round"/>
    <path d="M 310 318 L 266 354 L 282 364 L 318 338 Z"
          fill="url(#collarGrad)" stroke="#1E2542" stroke-width="4.2" stroke-linejoin="round"/>
    <line x1="201" y1="334" x2="233" y2="357" stroke="#38BDF8" stroke-width="2.6" stroke-linecap="round"/>
    <line x1="311" y1="334" x2="279" y2="357" stroke="#38BDF8" stroke-width="2.6" stroke-linecap="round"/>

    <!-- Chest ribbon bow -->
    <g id="chest-bow">
      <path d="M 256 350 L 234 378 L 247 380 L 256 358 L 265 380 L 278 378 Z"
            fill="url(#bowGrad)" stroke="#1E2542" stroke-width="3.6" stroke-linejoin="round"/>
      <path d="M 256 346 C 234 332, 218 344, 224 358 C 230 368, 246 362, 256 354 Z"
            fill="url(#bowGrad)" stroke="#1E2542" stroke-width="3.8" stroke-linejoin="round"/>
      <path d="M 256 346 C 278 332, 294 344, 288 358 C 282 368, 266 362, 256 354 Z"
            fill="url(#bowGrad)" stroke="#1E2542" stroke-width="3.8" stroke-linejoin="round"/>
      ${fourPointStar(256, 350, 10, 4.2, '#E0F2FE', '#1E2542', 2.4)}
    </g>

    <!-- Neck -->
    <path d="M 244 298 L 244 322 C 250 328, 262 328, 268 322 L 268 298 Z"
          fill="url(#skinGrad)" stroke="#1E2542" stroke-width="4.0"/>
    <path d="M 245 304 C 252 312, 260 312, 267 304 L 267 298 L 245 298 Z" fill="#E8B4A2" opacity="0.55"/>
  </g>`;

  // Arms & pose-specific props (rendered IN FRONT of torso)
  let armsAndProps = '';
  if (mode === 'idle') {
    armsAndProps = `
    <g id="arms-idle">
      <!-- Left sleeve curved inward -->
      <path d="M 204 324 C 176 340, 172 372, 198 380 C 212 384, 226 376, 232 368 L 222 350 C 214 356, 206 354, 208 342 Z"
            fill="url(#jacketGrad)" stroke="#1E2542" stroke-width="4.6" stroke-linejoin="round"/>
      <!-- Right sleeve curved inward -->
      <path d="M 308 324 C 336 340, 340 372, 314 380 C 300 384, 286 376, 280 368 L 290 350 C 298 356, 306 354, 304 342 Z"
            fill="url(#jacketGrad)" stroke="#1E2542" stroke-width="4.6" stroke-linejoin="round"/>
      <!-- Cute cyan sleeve cuffs -->
      <path d="M 218 350 L 231 368" stroke="#38BDF8" stroke-width="4.5" stroke-linecap="round"/>
      <path d="M 294 350 L 281 368" stroke="#38BDF8" stroke-width="4.5" stroke-linecap="round"/>
      <!-- Tiny chibi hands holding floating Gemini crystal -->
      <circle cx="234" cy="366" r="11" fill="url(#skinGrad)" stroke="#1E2542" stroke-width="4"/>
      <circle cx="278" cy="366" r="11" fill="url(#skinGrad)" stroke="#1E2542" stroke-width="4"/>
      <!-- Glowing Gemini 4-point star crystal in hands -->
      <g transform="translate(256,365)">
        <circle cx="0" cy="0" r="21" fill="#60A5FA" opacity="0.22"/>
        ${fourPointStar(0, 0, 22, 8.2, 'url(#starGem)', '#1E2542', 3.4)}
        <circle cx="-4" cy="-5" r="3.2" fill="#FFFFFF" opacity="0.92"/>
      </g>
    </g>`;
  } else if (mode === 'working') {
    armsAndProps = `
    <g id="arms-working">
      <!-- Left arm holding floating holographic terminal -->
      <path d="M 204 324 C 172 340, 166 372, 194 382 C 208 386, 218 378, 222 368 L 214 352 C 206 356, 202 352, 206 340 Z"
            fill="url(#jacketGrad)" stroke="#1E2542" stroke-width="4.6" stroke-linejoin="round"/>
      <!-- Right arm reaching forward to tap terminal -->
      <path d="M 308 324 C 338 336, 344 366, 318 378 C 304 384, 292 376, 286 364 L 296 348 C 304 354, 310 350, 306 338 Z"
            fill="url(#jacketGrad)" stroke="#1E2542" stroke-width="4.6" stroke-linejoin="round"/>
      <path d="M 210 352 L 222 370" stroke="#38BDF8" stroke-width="4.5" stroke-linecap="round"/>
      <path d="M 298 348 L 286 366" stroke="#38BDF8" stroke-width="4.5" stroke-linecap="round"/>

      <!-- Floating holographic mini-tablet -->
      <g transform="translate(256, 366) rotate(-4)">
        <rect x="-46" y="-26" width="92" height="54" rx="11"
              fill="url(#holoPad)" stroke="#1E2542" stroke-width="4.2"/>
        <rect x="-40" y="-20" width="80" height="42" rx="7"
              fill="#0F172A" opacity="0.72"/>
        <!-- Mini glowing code & thinking wave lines -->
        <rect x="-32" y="-12" width="24" height="5" rx="2.5" fill="#38BDF8"/>
        <rect x="-3" y="-12" width="16" height="5" rx="2.5" fill="#A78BFA"/>
        <rect x="-32" y="-2" width="40" height="5" rx="2.5" fill="#60A5FA"/>
        <rect x="-32" y="8" width="18" height="5" rx="2.5" fill="#34D399"/>
        <rect x="-10" y="8" width="28" height="5" rx="2.5" fill="#FBBF24"/>
        ${fourPointStar(26, -4, 9, 3.4, '#E0F2FE', '#1E2542', 1.6)}
      </g>

      <!-- Tiny hands gripping & tapping pad -->
      <circle cx="212" cy="368" r="10.5" fill="url(#skinGrad)" stroke="#1E2542" stroke-width="3.8"/>
      <circle cx="294" cy="364" r="10.5" fill="url(#skinGrad)" stroke="#1E2542" stroke-width="3.8"/>
    </g>`;
  } else {
    // happy: both arms raised cheerfully in celebration!
    armsAndProps = `
    <g id="arms-happy">
      <!-- Left arm raised up joyfully -->
      <path d="M 204 328 C 174 316, 152 294, 148 268 C 146 254, 168 248, 176 264 C 182 280, 194 294, 212 308 Z"
            fill="url(#jacketGrad)" stroke="#1E2542" stroke-width="4.6" stroke-linejoin="round"/>
      <path d="M 150 272 L 175 266" stroke="#38BDF8" stroke-width="4.5" stroke-linecap="round"/>
      <circle cx="159" cy="254" r="12" fill="url(#skinGrad)" stroke="#1E2542" stroke-width="4"/>

      <!-- Right arm raised up joyfully -->
      <path d="M 308 328 C 338 316, 360 294, 364 268 C 366 254, 344 248, 336 264 C 330 280, 318 294, 300 308 Z"
            fill="url(#jacketGrad)" stroke="#1E2542" stroke-width="4.6" stroke-linejoin="round"/>
      <path d="M 362 272 L 337 266" stroke="#38BDF8" stroke-width="4.5" stroke-linecap="round"/>
      <circle cx="353" cy="254" r="12" fill="url(#skinGrad)" stroke="#1E2542" stroke-width="4"/>
    </g>`;
  }

  // Head + Face + Ears + Expressions
  let eyesAndMouth = '';
  if (isHappy) {
    eyesAndMouth = `
    <g id="expr-happy">
      <!-- Cute happy closed arched eyes (^ ^) -->
      <path d="M 194 234 C 202 212, 228 212, 236 234" fill="none" stroke="#1E2542" stroke-width="6.5" stroke-linecap="round"/>
      <path d="M 192 229 L 185 223" stroke="#1E2542" stroke-width="4" stroke-linecap="round"/>
      <path d="M 276 234 C 284 212, 310 212, 318 234" fill="none" stroke="#1E2542" stroke-width="6.5" stroke-linecap="round"/>
      <path d="M 320 229 L 327 223" stroke="#1E2542" stroke-width="4" stroke-linecap="round"/>

      <!-- Happy eyebrows (tucked softly above eyes) -->
      <path d="M 198 205 C 208 200, 224 200, 232 205" fill="none" stroke="#5368AD" stroke-width="3.2" stroke-linecap="round" opacity="0.78"/>
      <path d="M 280 205 C 288 200, 304 200, 314 205" fill="none" stroke="#5368AD" stroke-width="3.2" stroke-linecap="round" opacity="0.78"/>

      <!-- Adorable happy open cat smile (:3 / D) -->
      <path d="M 242 263 Q 249 272, 256 264 Q 263 272, 270 263" fill="none" stroke="#1E2542" stroke-width="4.2" stroke-linecap="round" stroke-linejoin="round"/>
      <path d="M 248 267 C 250 281, 262 281, 264 267 Z" fill="#FF7597" stroke="#1E2542" stroke-width="3.2" stroke-linejoin="round"/>
    </g>`;
  } else {
    // Big sparkling jewel anime eyes (idle & working)
    const eyeSquint = isWorking ? 2 : 0;
    const renderEye = (cx, isLeft) => `
      <g>
        <!-- Sclera -->
        <ellipse cx="${cx}" cy="${234 + eyeSquint}" rx="23" ry="${26 - eyeSquint}" fill="#FFFFFF" stroke="#1E2542" stroke-width="3.2"/>
        <!-- Iris -->
        <ellipse cx="${cx + (isLeft ? 1 : -1)}" cy="${236 + eyeSquint}" rx="18.5" ry="${22 - eyeSquint}" fill="url(#irisGrad)"/>
        <!-- Deep upper iris shade -->
        <path d="M ${cx - 18} ${232 + eyeSquint} A 18.5 20 0 0 1 ${cx + 18} ${232 + eyeSquint} C ${cx + 10} ${237 + eyeSquint}, ${cx - 10} ${237 + eyeSquint}, ${cx - 18} ${232 + eyeSquint} Z"
              fill="#17204D" opacity="0.52"/>
        <!-- Pupil -->
        <ellipse cx="${cx + (isLeft ? 1 : -1)}" cy="${237 + eyeSquint}" rx="8.5" ry="10.5" fill="#13193B"/>
        <!-- Bottom aqua luminous crescent -->
        <path d="M ${cx - 11} 248 C ${cx - 4} 256, ${cx + 6} 256, ${cx + 12} 248"
              fill="none" stroke="#BAE6FD" stroke-width="4.2" stroke-linecap="round" opacity="0.92"/>
        <!-- Main glossy catchlight -->
        <ellipse cx="${cx - 7}" cy="${225 + eyeSquint}" rx="6.2" ry="7.2" transform="rotate(-14 ${cx - 7} ${225 + eyeSquint})" fill="#FFFFFF"/>
        <!-- Tiny sparkle star catchlight -->
        ${fourPointStar(cx + 9, 244, 5.2, 1.9, '#FFFFFF', 'none', 0)}
        <circle cx="${cx + 10}" cy="${229 + eyeSquint}" r="2.6" fill="#FFFFFF" opacity="0.9"/>
        <!-- Thick curved anime upper eyelash -->
        <path d="M ${cx - 26} ${224 + eyeSquint} C ${cx - 16} ${204 + eyeSquint}, ${cx + 16} ${204 + eyeSquint}, ${cx + 26} ${224 + eyeSquint}"
              fill="none" stroke="#1B213A" stroke-width="7.2" stroke-linecap="round"/>
        <!-- Cute outer lash flick -->
        <path d="M ${isLeft ? cx - 24 : cx + 24} ${222 + eyeSquint} L ${isLeft ? cx - 31 : cx + 31} ${216 + eyeSquint}"
              stroke="#1B213A" stroke-width="4.4" stroke-linecap="round"/>
      </g>`;

    const brows = isWorking
      ? `
        <path d="M 196 199 C 208 201, 222 204, 232 208" fill="none" stroke="#475999" stroke-width="3.8" stroke-linecap="round"/>
        <path d="M 316 199 C 304 201, 290 204, 280 208" fill="none" stroke="#475999" stroke-width="3.8" stroke-linecap="round"/>`
      : `
        <path d="M 196 202 C 206 196, 222 196, 232 201" fill="none" stroke="#475999" stroke-width="3.6" stroke-linecap="round"/>
        <path d="M 280 201 C 290 196, 306 196, 316 202" fill="none" stroke="#475999" stroke-width="3.6" stroke-linecap="round"/>`;

    const mouth = isWorking
      ? `<path d="M 248 265 Q 252 271, 256 266 Q 260 271, 264 265" fill="none" stroke="#1E2542" stroke-width="3.6" stroke-linecap="round" stroke-linejoin="round"/>`
      : `<path d="M 245 264 Q 256 276, 267 264" fill="none" stroke="#1E2542" stroke-width="4.0" stroke-linecap="round"/>`;

    // Sleek cyber glasses for 'working' mode!
    const glasses = isWorking
      ? `
      <g id="cyber-glasses">
        <rect x="184" y="212" width="60" height="46" rx="14"
              fill="#38BDF8" fill-opacity="0.14" stroke="#22D3EE" stroke-width="4.2"/>
        <rect x="268" y="212" width="60" height="46" rx="14"
              fill="#38BDF8" fill-opacity="0.14" stroke="#22D3EE" stroke-width="4.2"/>
        <path d="M 244 233 Q 256 229, 268 233" fill="none" stroke="#22D3EE" stroke-width="4.2" stroke-linecap="round"/>
        <!-- Crisp lens glare slash -->
        <line x1="194" y1="224" x2="206" y2="216" stroke="#FFFFFF" stroke-width="3.5" stroke-linecap="round" opacity="0.82"/>
        <line x1="278" y1="224" x2="290" y2="216" stroke="#FFFFFF" stroke-width="3.5" stroke-linecap="round" opacity="0.82"/>
      </g>`
      : '';

    eyesAndMouth = `
    <g id="expr-normal">
      ${renderEye(214, true)}
      ${renderEye(298, false)}
      ${brows}
      ${mouth}
      ${glasses}
    </g>`;
  }

  // State-specific floating cute FX accents (clean outlined shapes, no messy glow bleed)
  let stateFx = '';
  if (isWorking) {
    stateFx = `
    <g id="working-fx">
      ${fourPointStar(124, 114, 15, 5.2, '#38BDF8', '#1E2542', 2.8)}
      ${fourPointStar(392, 126, 13, 4.5, '#A78BFA', '#1E2542', 2.6)}
      ${fourPointStar(406, 154, 8, 2.8, '#FBBF24', '#1E2542', 2.0)}
    </g>`;
  } else if (isHappy) {
    stateFx = `
    <g id="happy-fx">
      <!-- Cute glossy pink heart -->
      <path d="M 392 126 C 392 112, 372 110, 372 124 C 372 138, 392 150, 392 150 C 392 150, 412 138, 412 124 C 412 110, 392 112, 392 126 Z"
            fill="#FF6B9D" stroke="#1E2542" stroke-width="3.8" stroke-linejoin="round"/>
      <ellipse cx="382" cy="122" rx="4" ry="2.5" transform="rotate(-30 382 122)" fill="#FFFFFF" opacity="0.85"/>
      <!-- Warm gold & cyan celebration sparkles -->
      ${fourPointStar(114, 118, 15, 5.2, '#FBBF24', '#1E2542', 2.6)}
      ${fourPointStar(94, 152, 8.5, 3.0, '#38BDF8', '#1E2542', 2.1)}
      ${fourPointStar(412, 166, 10.5, 3.6, '#F472B6', '#1E2542', 2.3)}
    </g>`;
  }

  const head = `
  <g id="head">
    <!-- Cyber cat-ear headband (behind top fringe, anchored cleanly to head) -->
    <g id="cat-ears">
      <!-- Headband arch -->
      <path d="M 164 176 C 178 106, 334 106, 348 176" fill="none" stroke="#1E2542" stroke-width="11" stroke-linecap="round"/>
      <path d="M 164 176 C 178 106, 334 106, 348 176" fill="none" stroke="#2D3C75" stroke-width="5.5" stroke-linecap="round"/>
      <!-- Left cyber cat ear -->
      <path d="M 162 154 C 154 114, 168 78, 190 74 C 206 72, 224 98, 228 124 Z"
            fill="#243061" stroke="#1E2542" stroke-width="5.2" stroke-linejoin="round"/>
      <path d="M 174 142 C 170 116, 178 95, 190 92 C 200 91, 211 108, 214 124 Z"
            fill="url(#earInner)" stroke="#1E2542" stroke-width="3.0" stroke-linejoin="round"/>
      <!-- Right cyber cat ear -->
      <path d="M 350 154 C 358 114, 344 78, 322 74 C 306 72, 288 98, 284 124 Z"
            fill="#243061" stroke="#1E2542" stroke-width="5.2" stroke-linejoin="round"/>
      <path d="M 338 142 C 342 116, 334 95, 322 92 C 312 91, 301 108, 298 124 Z"
            fill="url(#earInner)" stroke="#1E2542" stroke-width="3.0" stroke-linejoin="round"/>
    </g>

    <!-- Cute chibi face shape (soft rounded cheeks & delicate chin) -->
    <path d="M 164 210
             C 162 150, 200 120, 256 120
             C 312 120, 350 150, 348 210
             C 348 258, 324 294, 276 304
             C 262 307, 250 307, 236 304
             C 188 294, 164 258, 164 210 Z"
          fill="url(#skinGrad)" stroke="#1E2542" stroke-width="5.0" stroke-linejoin="round"/>

    <!-- Soft rosy anime cheek blushes -->
    <ellipse cx="196" cy="259" rx="24" ry="13" fill="url(#blushGrad)"/>
    <ellipse cx="316" cy="259" rx="24" ry="13" fill="url(#blushGrad)"/>
    <!-- Cute anime cheek blush lines -->
    <g stroke="#FF6B9D" stroke-width="2.4" stroke-linecap="round" opacity="${isHappy ? '0.88' : '0.62'}">
      <line x1="186" y1="262" x2="191" y2="256"/>
      <line x1="194" y1="263" x2="199" y2="257"/>
      <line x1="312" y1="263" x2="317" y2="257"/>
      <line x1="320" y1="262" x2="325" y2="256"/>
    </g>

    <!-- Subtle cute nose dot -->
    <circle cx="256" cy="252" r="1.5" fill="#D99B8A" opacity="0.65"/>

    <!-- Eyes, brows & mouth -->
    ${eyesAndMouth}

    <!-- Forehead hair shadow cast gently by bangs -->
    <path d="M 170 198 C 194 210, 218 206, 236 196 C 248 212, 266 212, 278 196 C 296 206, 320 210, 342 198 L 342 172 L 170 172 Z"
          fill="#8A9CE0" opacity="0.22"/>

    <!-- Front hair dome, bangs & cheek side-locks -->
    <g id="front-hair">
      <!-- Hair crown & layered anime bangs -->
      <path d="M 152 222
               C 144 152, 186 106, 256 106
               C 326 106, 368 152, 360 222
               C 362 262, 350 296, 336 310
               C 340 278, 342 246, 338 204
               C 324 214, 312 204, 304 186
               C 298 206, 286 214, 276 196
               C 268 216, 256 220, 250 192
               C 242 216, 226 216, 218 194
               C 208 210, 194 214, 174 202
               C 170 246, 172 278, 176 310
               C 162 296, 150 262, 152 222 Z"
            fill="url(#hairMain)" stroke="#1E2542" stroke-width="5.0" stroke-linejoin="round"/>

      <!-- Angel-ring glossy anime hair highlight band -->
      <path d="M 184 156 C 216 140, 296 140, 328 156 C 322 167, 292 155, 256 155 C 220 155, 190 167, 184 156 Z"
            fill="url(#hairShine)"/>
      <!-- Cute ahoge (呆毛) on crown -->
      <path d="M 254 108 C 244 82, 268 72, 280 86 C 268 86, 262 96, 262 108 Z"
            fill="url(#hairMain)" stroke="#1E2542" stroke-width="4.2" stroke-linejoin="round"/>

      <!-- Subtle inner bang definition lines -->
      <path d="M 218 154 C 216 172, 216 184, 218 194" fill="none" stroke="#5D74C7" stroke-width="2.4" stroke-linecap="round" opacity="0.6"/>
      <path d="M 250 152 C 250 170, 250 182, 250 192" fill="none" stroke="#5D74C7" stroke-width="2.4" stroke-linecap="round" opacity="0.6"/>
      <path d="M 294 156 C 296 170, 300 180, 304 186" fill="none" stroke="#5D74C7" stroke-width="2.4" stroke-linecap="round" opacity="0.6"/>
    </g>

    <!-- Signature Google 4-color 4-point sparkle star hairclip! -->
    <g id="four-color-hairclip" transform="translate(306, 172) rotate(14)">
      <rect x="-24" y="-6" width="48" height="12" rx="6" fill="#1E2542" opacity="0.88"/>
      ${fourPointStar(-16, 0, 10.5, 4.0, '#4285F4', '#1E2542', 2.0)}
      ${fourPointStar(-4, -1, 9.2, 3.5, '#EA4335', '#1E2542', 2.0)}
      ${fourPointStar(8, 0, 9.2, 3.5, '#FBBC05', '#1E2542', 2.0)}
      ${fourPointStar(19, 1, 8.8, 3.3, '#34A853', '#1E2542', 2.0)}
    </g>
  </g>`;

  return `<?xml version="1.0" encoding="UTF-8"?>
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="1024" height="1024">
  ${defs}
  ${backHalo}
  ${backHair}
  ${legs}
  ${torso}
  ${head}
  ${armsAndProps}
  ${stateFx}
</svg>`;
}

// Wrap SVG in minimal transparent HTML so Edge renders exact 512x512@2x = 1024x1024 with alpha=0
function renderTransparentPng(edgePath, svgText, outPng, size = 512) {
  const htmlPath = join(tmpDir, 'render.html');
  const html = `<!DOCTYPE html>
<html>
<head>
<meta charset="utf-8"/>
<style>
  html, body {
    margin: 0; padding: 0; width: ${size}px; height: ${size}px;
    background: transparent !important; overflow: hidden;
  }
  svg { width: ${size}px; height: ${size}px; display: block; }
</style>
</head>
<body>${svgText}</body>
</html>`;
  writeFileSync(htmlPath, html, 'utf-8');
  const url = pathToFileURL(htmlPath).href;
  const userDataDir = join(tmpDir, 'edge-profile');
  mkdirSync(userDataDir, { recursive: true });

  execFileSync(edgePath, [
    '--headless=new',
    '--disable-gpu',
    '--hide-scrollbars',
    '--default-background-color=00000000',
    `--force-device-scale-factor=2`,
    `--window-size=${size},${size}`,
    `--user-data-dir=${userDataDir}`,
    `--screenshot=${outPng}`,
    url,
  ], { stdio: 'pipe', timeout: 25000 });
}

// Build a clean 64x64 / 256x256 PNG-embedded Windows .ico from jemmy_idle.png
function writeIcoFromPng(pngPath, icoPath) {
  const png = readFileSync(pngPath);
  const header = Buffer.alloc(6 + 16);
  header.writeUInt16LE(0, 0); // reserved
  header.writeUInt16LE(1, 2); // type = icon
  header.writeUInt16LE(1, 4); // count = 1
  header.writeUInt8(0, 6);    // width = 256 (0 means 256)
  header.writeUInt8(0, 7);    // height = 256
  header.writeUInt8(0, 8);    // color palette
  header.writeUInt8(0, 9);    // reserved
  header.writeUInt16LE(1, 10); // planes
  header.writeUInt16LE(32, 12); // bpp
  header.writeUInt32LE(png.length, 14);
  header.writeUInt32LE(22, 18); // offset
  writeFileSync(icoPath, Buffer.concat([header, png]));
}

const edgePath = findEdge();
for (const mode of ['idle', 'working', 'happy']) {
  const svg = buildSvg(mode);
  writeFileSync(join(avatarDir, `jemmy_${mode}.svg`), svg, 'utf-8');
  const outPng = join(avatarDir, `jemmy_${mode}.png`);
  renderTransparentPng(edgePath, svg, outPng, 512);
  console.log(`Rendered ${outPng}`);
}

// Also render a zoomed face-centered 256x256 PNG for crisp Windows tray .ico
const faceSvg = buildSvg('idle').replace('viewBox="0 0 512 512"', 'viewBox="104 42 304 304"');
const iconPng = join(tmpDir, 'tray_256.png');
renderTransparentPng(edgePath, faceSvg, iconPng, 128); // @2x = 256x256
writeIcoFromPng(iconPng, join(avatarDir, 'jemmy.ico'));
console.log('Generated jemmy.ico');
try { unlinkSync(join(tmpDir, 'render.html')); } catch {}
