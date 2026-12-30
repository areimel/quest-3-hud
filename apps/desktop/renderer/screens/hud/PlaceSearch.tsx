import { useEffect, useReducer } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { limits } from "@quest3hud/schema/contract";
import { useMutation, useOp } from "../../data/ops";
import { SEARCH_DELAY_MS, emptySearch, formatCoordinates, searchReducer, searchStatus, waiting } from "./searchModel";

export function PlaceSearch() {
  const [search, dispatch] = useReducer(searchReducer, emptySearch);
  const unsent = waiting(search);
  useEffect(() => {
    if (!unsent) return;
    const id = setTimeout(() => dispatch({ type: "settle" }), SEARCH_DELAY_MS);
    return () => clearTimeout(id);
  }, [search.text, unsent]);

  // Never refetched on a change: that would send the search again.
  const found = useOp("weather.searchPlaces", search.query ? { query: search.query } : null, { invalidatedBy: [] });
  const set = useMutation("weather.setPlace");
  const status = searchStatus(search, { places: found.data?.places, failed: found.error !== null });

  return (
    <div className="flex flex-col gap-2">
      <Label htmlFor="place-search">Find a place</Label>
      <Input
        id="place-search"
        placeholder="Town or city"
        maxLength={limits.placeNameMaxLength}
        value={search.text}
        onChange={(e) => dispatch({ type: "type", text: e.target.value })}
      />
      <p aria-live="polite" className="text-xs text-muted-foreground empty:hidden">
        {status === "pending" ? "Searching…" : status === "none" ? "No place found." : ""}
      </p>
      {status === "failed" && (
        <div role="alert" className="flex items-center justify-between gap-3">
          <p className="text-destructive">{found.error?.message}</p>
          <Button variant="outline" size="sm" onClick={found.refresh}>Try again</Button>
        </div>
      )}
      {status === "results" && (
        <ul className="flex flex-col gap-1" aria-label="Places found">
          {found.data?.places.map((place) => (
            <li key={`${place.placeName} ${place.latitude} ${place.longitude}`}>
              <Button
                variant="ghost"
                className="h-auto w-full justify-between gap-3 text-left whitespace-normal"
                disabled={set.pending}
                onClick={() => void set.run(place).then((saved) => saved && dispatch({ type: "clear" }))}
              >
                <span>{place.placeName}</span>
                <span className="shrink-0 font-mono text-xs text-muted-foreground">
                  {formatCoordinates(place.latitude, place.longitude)}
                </span>
              </Button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
