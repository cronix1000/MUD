function on_create(context)
    return {
        success = true,
        actionType = "none"
    }
end

function on_use(context)
    return {
        success = true,
        actionType = "none",
        message = "The circle's grooves are empty and cold. Nothing is inscribed here yet."
    }
end
