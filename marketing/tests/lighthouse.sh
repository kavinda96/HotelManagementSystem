set -eu
mkdir -p results
for mode in mobile desktop; do
  extra=""
  if [ "$mode" = desktop ]; then extra="--preset=desktop"; fi
  ./node_modules/.bin/lighthouse http://127.0.0.1:3000/ --quiet --output=json --output-path="results/$mode.json" --chrome-flags="--headless --no-sandbox --disable-dev-shm-usage" $extra
  node -e "const report=require('./results/$mode.json'); console.log('$mode',Object.values(report.categories).map(c=>[c.title,c.score]))"
done
