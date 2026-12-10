// Generates Angular environment files from process env at build time (Vercel-safe).
import { writeFileSync, mkdirSync } from 'fs';
mkdirSync('src/environments', { recursive: true });
const apiUrl = process.env.API_URL || 'http://localhost:5000';
const siteUrl = process.env.SITE_URL || 'http://localhost:3000';
const body = `export const environment = { production: true, apiUrl: '${apiUrl}', siteUrl: '${siteUrl}' };\n`;
writeFileSync('src/environments/environment.ts', body);
writeFileSync('src/environments/environment.prod.ts', body);
console.log('environment written for', apiUrl);
